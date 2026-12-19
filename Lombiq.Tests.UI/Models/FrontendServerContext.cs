using CliWrap;
using System;
using System.Threading.Tasks;

namespace Lombiq.Tests.UI.Models;

public class FrontendServerContext
{
    public int Port { get; set; }
    public required CommandTask<CommandResult> Task { get; set; }
    public required Func<Task> StopAsync { get; set; }
}
