using CliWrap;
using Lombiq.HelpfulLibraries.Cli;
using Lombiq.HelpfulLibraries.Common.Utilities;
using Lombiq.Tests.Helpers;
using Lombiq.Tests.UI.Exceptions;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Services;

public class SqlServerConfiguration
{
    public const string DatabaseIdPlaceholder = "{{id}}";

    /// <summary>
    /// Gets or sets the template to use to generate SQL Server connection strings. It needs to contain the <see
    /// cref="DatabaseIdPlaceholder"/> placeholder in the database name so unique database names can be generated for
    /// concurrently running UI tests.
    /// </summary>
    public string ConnectionStringTemplate { get; set; } = TestConfigurationManager.GetConfiguration(
        "SqlServerDatabaseConfiguration:ConnectionStringTemplate",
        $"Server=.;Database=LombiqUITestingToolbox_{DatabaseIdPlaceholder};Integrated Security=True;" +
            "Connection Timeout=60;ConnectRetryCount=15;ConnectRetryInterval=5;TrustServerCertificate=True;Encrypt=False");
}

public class SqlServerRunningContext
{
    public string ConnectionString { get; }

    public SqlServerRunningContext(string connectionString) => ConnectionString = connectionString;
}

public sealed class SqlServerManager : IAsyncDisposable
{
    private const string DbSnapshotName = "Database.bak";

    private static readonly PortLeaseManager _portLeaseManager;
    private static readonly SemaphoreSlim _semaphore = new(1, 1);

    private readonly CliProgram _docker = new("docker");
    private readonly SqlServerConfiguration _configuration;
    private readonly CancellationTokenSource _cancellationTokenSource = new();

    private int _databaseId;
    private string _serverName;
    private string _databaseName;
    private string _userId;
    private string _password;
    private bool _isDisposed;

    static SqlServerManager()
    {
        var agentIndexTimesHundred = TestConfigurationManager.GetAgentIndexOrDefault() * 100;
        _portLeaseManager = new PortLeaseManager(13000 + agentIndexTimesHundred, 13099 + agentIndexTimesHundred);
    }

    public SqlServerManager(SqlServerConfiguration configuration) => _configuration = configuration;

    public async Task<SqlServerRunningContext> CreateDatabaseAsync()
    {
        _databaseId = await _portLeaseManager.LeaseAvailableRandomPortAsync(_cancellationTokenSource.Token);

        var connectionString = _configuration.ConnectionStringTemplate
            .Replace(SqlServerConfiguration.DatabaseIdPlaceholder, _databaseId.ToTechnicalString(), StringComparison.Ordinal);

        var connection = new SqlConnectionStringBuilder(connectionString);
        _serverName = connection.DataSource;
        _databaseName = connection.InitialCatalog;
        _userId = connection.UserID;
        _password = connection.Password;

        var server = CreateServer();

        DropDatabaseIfExists(server);

        new Database(server, _databaseName).Create();

        return new SqlServerRunningContext(connectionString);
    }

    /// <summary>
    /// Takes a snapshot of the SQL Server database and saves it to the specified directory. If the SQL Server is
    /// running on the local machine's file system, then <paramref name="snapshotDirectoryPathRemote"/> and <paramref
    /// name="snapshotDirectoryPathLocal"/> should be the same or the latter can be left at the default <see
    /// langword="null"/> value.
    /// </summary>
    /// <param name="snapshotDirectoryPathRemote">
    /// The location of the save directory on the SQL Server's machine. If it's a path in a Docker machine it must
    /// follow the container's conventions (e.g. a Linux SQL Server container should have forward slash paths even on a
    /// Windows host).
    /// </param>
    /// <param name="snapshotDirectoryPathLocal">
    /// The location of the directory where the saved database snapshot can be accessed from the local system. If <see
    /// langword="null"/>, it takes on the value of <paramref name="snapshotDirectoryPathRemote"/>.
    /// </param>
    /// <param name="containerName">
    /// The identifier of the Docker container where <paramref name="snapshotDirectoryPathRemote"/> is. If the server is
    /// not in a Docker container then it should be <see langword="null"/>.
    /// </param>
    /// <param name="useCompressionIfAvailable">
    /// If set to <see langword="true"/> and the database engine supports it, then <see
    /// cref="BackupCompressionOptions.On"/> will be used.
    /// </param>
    public async Task TakeSnapshotAsync(
        string snapshotDirectoryPathRemote,
        string? snapshotDirectoryPathLocal = null,
        string? containerName = null,
        bool useCompressionIfAvailable = false)
    {
        DebugHelper.WriteLineTimestamped("Entering SqlServerManager semaphore in TakeSnapshotAsync().");

        await _semaphore.WaitAsync(_cancellationTokenSource.Token);
        try
        {
            var filePathRemote = GetSnapshotFilePath(snapshotDirectoryPathRemote);
            var filePathLocal = GetSnapshotFilePath(snapshotDirectoryPathLocal ?? snapshotDirectoryPathRemote);
            var directoryPathLocal =
                Path.GetDirectoryName(filePathLocal) ??
                throw new InvalidOperationException($"Failed to get the directory path for local path \"{filePathLocal}\".");

            FileSystemHelper.EnsureDirectoryExists(directoryPathLocal);
            if (File.Exists(filePathLocal)) File.Delete(filePathLocal);

            var server = CreateServer();

            KillDatabaseProcesses(server);

            var useCompression =
                useCompressionIfAvailable &&
                (server.EngineEdition == Edition.EnterpriseOrDeveloper || server.EngineEdition == Edition.Standard);

            var backup = new Backup
            {
                Action = BackupActionType.Database,
                CopyOnly = true,
                Checksum = true,
                Incremental = false,
                ContinueAfterError = false,
                // We don't need compression for setup snapshots as those backups will be only short-lived and we want
                // them to be fast.
                CompressionOption = useCompression ? BackupCompressionOptions.On : BackupCompressionOptions.Off,
                SkipTapeHeader = true,
                UnloadTapeAfter = false,
                NoRewind = true,
                FormatMedia = true,
                Initialize = true,
                Database = _databaseName,
            };

            var destination = new BackupDeviceItem(filePathRemote, DeviceType.File);
            backup.Devices.Add(destination);
            // We could use SqlBackupAsync() too but that's not Task-based async, we'd need to subscribe to an event
            // which is messy.
            backup.SqlBackup(server);

            if (!string.IsNullOrEmpty(containerName))
            {
                if (File.Exists(filePathLocal)) File.Delete(filePathLocal);

                await Cli.Wrap("docker")
                    .WithArguments(["cp", $"{containerName}:{filePathRemote}", filePathLocal])
                    .ExecuteAsync(_cancellationTokenSource.Token);
            }

            if (!File.Exists(filePathLocal))
            {
                throw filePathLocal == filePathRemote
                    ? new InvalidOperationException($"A file wasn't created at \"{filePathLocal}\".")
                    : new FileNotFoundException(
                        $"A file was created at \"{filePathRemote}\" but it doesn't appear at \"{filePathLocal}\". " +
                        "Are the two bound together? If you are using Docker, did you set up the local volume?");
            }
        }
        finally
        {
            DebugHelper.WriteLineTimestamped("Exiting SqlServerManager semaphore in TakeSnapshotAsync().");
            _semaphore.Release();
        }
    }

    public async Task RestoreSnapshotAsync(
        string snapshotDirectoryPathRemote,
        string snapshotDirectoryPathLocal,
        string containerName,
        int maxRetries = 3)
    {
        DebugHelper.WriteLineTimestamped("Entering SqlServerManager semaphore in RestoreSnapshotAsync().");

        await _semaphore.WaitAsync(_cancellationTokenSource.Token);
        try
        {
            if (_isDisposed)
            {
                throw new InvalidOperationException("This instance was already disposed.");
            }

            var server = CreateServer();

            if (!server.Databases.Contains(_databaseName))
            {
                throw new InvalidOperationException(
                    $"The database {_databaseName} doesn't exist. Something may have dropped it.");
            }

            if (!string.IsNullOrEmpty(containerName))
            {
                var remote = GetSnapshotFilePath(snapshotDirectoryPathRemote);
                var local = GetSnapshotFilePath(snapshotDirectoryPathLocal);

                // Clean up leftovers.
                await DockerExecuteAsync(containerName, "rm", "-f", remote);

                await EnsureDockerFileExistsAsync(local, containerName, remote, maxRetries);

                // Reset ownership.
                await DockerExecuteAsync(containerName, "bash", "-c", $"chown mssql:root '{remote}'");
            }

            var restore = new Restore();
            restore.Devices.AddDevice(GetSnapshotFilePath(snapshotDirectoryPathRemote), DeviceType.File);
            restore.Database = _databaseName;
            restore.ReplaceDatabase = true;

            // Since the DB is restored under a different name this relocation magic needs to happen. Taken from:
            // https://stackoverflow.com/a/17547737/220230.
            var dataFile = new RelocateFile
            {
                LogicalFileName = restore.ReadFileList(server).Rows[0][0].ToString(),
                PhysicalFileName = server.Databases[_databaseName].FileGroups[0].Files[0].FileName,
            };

            var logFile = new RelocateFile
            {
                LogicalFileName = restore.ReadFileList(server).Rows[1][0].ToString(),
                PhysicalFileName = server.Databases[_databaseName].LogFiles[0].FileName,
            };

            restore.RelocateFiles.Add(dataFile);
            restore.RelocateFiles.Add(logFile);

            // Killing connections alone leaves a window for pooled connections to reconnect before the restore, causing
            // random "Exclusive access could not be obtained" errors.
            // Keep this test database offline until the restore recovers it, preventing new connections as well.
            var databaseIdentifier = "[" + _databaseName.Replace("]", "]]", StringComparison.Ordinal) + "]";
            await server.ConnectionContext.ExecuteNonQueryAsync(
                $"ALTER DATABASE {databaseIdentifier} SET OFFLINE WITH ROLLBACK IMMEDIATE",
                _cancellationTokenSource.Token);

            try
            {
                // We're not using SqlRestoreAsync() due to the same reason we're not using SqlBackupAsync().
                restore.SqlRestore(server);
            }
            finally
            {
                // A failure before the restore starts must not leave the database offline.
                var database = server.Databases[_databaseName];
                await database.RefreshAsync(_cancellationTokenSource.Token);
                if (database.Status.HasFlag(DatabaseStatus.Offline)) database.SetOnline();
            }
        }
        finally
        {
            DebugHelper.WriteLineTimestamped("Exiting SqlServerManager semaphore in RestoreSnapshotAsync().");
            _semaphore.Release();
        }
    }

    private Task DockerExecuteAsync(string containerName, params object[] command) =>
        _docker.ExecuteAsync(_cancellationTokenSource.Token, CreateArguments(containerName, command));

    private Task<string> DockerExecuteAndGetOutputAsync(string containerName, params object[] command) =>
        _docker.ExecuteAndGetOutputAsync(_cancellationTokenSource.Token, CreateArguments(containerName, command));

    private static object[] CreateArguments(string containerName, params object[] command)
    {
        var arguments = new List<object> { "exec", "-u", 0, containerName };
        arguments.AddRange(command);

        return [.. arguments];
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;

        _isDisposed = true;
        await _cancellationTokenSource.CancelAsync();
        _cancellationTokenSource.Dispose();

        DropDatabaseIfExists(CreateServer());

        // This is already a clean-up method, no need to forward a CancellationToken.
        await _portLeaseManager.StopLeaseAsync(_databaseId, CancellationToken.None);
    }

    // It's easier to use the server name directly instead of the connection string as that also requires the referenced
    // database to exist.
    private Server CreateServer() =>
        string.IsNullOrWhiteSpace(_password)
            ? new Server(_serverName)
            : new Server(new ServerConnection(_serverName, _userId, _password));

    private void DropDatabaseIfExists(Server server)
    {
        if (!server.Databases.Contains(_databaseName)) return;

        const int maxTryCount = 10;
        var i = 0;
        var dbDropExceptions = new List<Exception>(maxTryCount);
        while (i < maxTryCount)
        {
            i++;

            try
            {
                KillDatabaseProcesses(server);
                server.Databases[_databaseName].Drop();

                return;
            }
            catch (FailedOperationException ex)
            {
                dbDropExceptions.Add(ex);

                if (i == maxTryCount)
                {
                    throw new AggregateException(
                        $"Dropping the database {_databaseName} failed {maxTryCount} times and won't be retried again.",
                        dbDropExceptions);
                }

                Thread.Sleep(10000);
            }
        }
    }

    private void KillDatabaseProcesses(Server server)
    {
        try
        {
            server.KillAllProcesses(_databaseName);
        }
        catch (FailedOperationException)
        {
            // This can throw all kinds of random exceptions when the server is under load that don't actually cause any
            // issues.
        }
    }

    private static string GetSnapshotFilePath(string snapshotDirectoryPath) =>
        snapshotDirectoryPath[0] switch
        {
            // Extract "~" home character when working with Unix path from Unix host.
            '~' => Path.Combine(
                Environment.GetEnvironmentVariable("HOME")!,
                snapshotDirectoryPath[2..],
                DbSnapshotName),
            // Ensure proper Unix path in Windows host.
            '/' => $"{snapshotDirectoryPath.TrimEnd('/')}/{DbSnapshotName}",
            _ => Path.Combine(Path.GetFullPath(snapshotDirectoryPath), DbSnapshotName),
        };

    private async Task EnsureDockerFileExistsAsync(string local, string containerName, string remote, int maxRetries)
    {
        var retryCount = 0;

        string result;

        do
        {
            _cancellationTokenSource.Token.ThrowIfCancellationRequested();

            try
            {
                // Copy back snapshot.
                await _docker.ExecuteAsync(
                    _cancellationTokenSource.Token,
                    "cp",
                    Path.Combine(local),
                    $"{containerName}:{remote}");

                result = await DockerExecuteAndGetOutputAsync(containerName, "ls", Path.GetDirectoryName(remote));

                if (string.IsNullOrEmpty(result))
                {
                    DebugHelper.WriteLineTimestamped($"Attempt {(retryCount + 1).ToTechnicalString()} of copying " +
                        "snapshot failed. Retrying...");
                }
            }
            catch (InvalidOperationException invalidOperationException)
            {
                result = string.Empty;
                DebugHelper.WriteLineTimestamped($"Attempt {(retryCount + 1).ToTechnicalString()} of copying snapshot" +
                    $" failed with InvalidOperationException: {invalidOperationException.Message}. Retrying...");
            }

            retryCount++;

            await Task.Delay(1000, _cancellationTokenSource.Token);
        }
        while (string.IsNullOrEmpty(result) && retryCount < maxRetries + 1);

        if (string.IsNullOrEmpty(result))
        {
            throw new DockerFileCopyException(
                $"Failed to copy snapshot file to \"{remote}\" after {maxRetries.ToTechnicalString()} retries.");
        }
    }
}
