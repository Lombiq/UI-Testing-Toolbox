using Atata;
using System;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Services;

public class NullLogManager : ILogManager
{
    public static ILogManager Instance { get; } = new NullLogManager();

    private NullLogManager()
    {
    }

    public void Log(LogLevel level, string? message, Exception? exception = null) { }
    public void Log(DateTime utcTimestamp, LogLevel level, string? message, Exception? exception = null) { }
    public void Trace(string message) { }
    public void Debug(string message) { }
    public void Info(string message) { }
    public void Warn(string message) { }
    public void Warn(Exception exception) { }
    public void Warn(Exception exception, string message) { }
    public void Error(Exception exception) { }
    public void Error(string message) { }
    public void Error(Exception exception, string message) { }
    public void Fatal(Exception exception) { }
    public void Fatal(string message) { }
    public void Fatal(Exception exception, string message) { }
    public void ExecuteSection(LogSection section, Action action) { }
    public TResult ExecuteSection<TResult>(LogSection section, Func<TResult> function) => function();
    public Task ExecuteSectionAsync(LogSection section, Func<Task> function) => function();
    public Task<TResult> ExecuteSectionAsync<TResult>(LogSection section, Func<Task<TResult>> function) => function();
    public ILogManager ForSource(string source) => this;
    public ILogManager ForCategory(string category) => this;
    public ILogManager ForCategory<TCategory>() => this;
    public ILogManager CreateSubLog() => this;
    public ILogManager CreateSubLogForCategory(string category) => this;
}
