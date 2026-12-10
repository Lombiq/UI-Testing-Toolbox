using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Helpers;

internal static class OrchardCoreDirectoryHelper
{
    /// <summary>
    /// Copies an Orchard Core application folder to a new location, without any generated or temporary files.
    /// </summary>
    public static async Task CopyAppFolderAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        var destinationAppData = Path.Combine(destinationPath, "App_Data");
        DirectoryHelper.CopyDirectoryIfExists(Path.Combine(sourcePath, "App_Data"), destinationAppData);

        // It's easier to delete the logs folder from the destination then to exclude it from the copy.
        var logsPath = Path.Combine(destinationAppData, "logs");
        await DirectoryHelper.SafelyDeleteDirectoryIfExistsAsync(logsPath, cancellationToken);

        CopyAppConfigFiles(sourcePath, destinationPath, cancellationToken);
    }

    public static void CopyAppConfigFiles(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        var configFilePaths = Directory
            .EnumerateFiles(sourcePath)
            .Where(filePath =>
                filePath.EndsWithOrdinalIgnoreCase(".config") ||
                filePath.EndsWithOrdinalIgnoreCase(".json"));

        foreach (var filePath in configFilePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(filePath, Path.Combine(destinationPath, Path.GetFileName(filePath)));
        }

        cancellationToken.ThrowIfCancellationRequested();

        var recipesSourceFolderPath = Path.Combine(sourcePath, "Recipes");
        DirectoryHelper.CopyDirectoryIfExists(recipesSourceFolderPath, Path.Combine(destinationPath, "Recipes"));
    }

    public static string GetAppRootPath(string appAssemblyPath) =>
        Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(appAssemblyPath)))) ??
        throw new DirectoryNotFoundException("Couldn't find the app root path.");
}
