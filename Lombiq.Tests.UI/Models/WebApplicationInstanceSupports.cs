using Lombiq.Tests.UI.Services;

namespace Lombiq.Tests.UI.Models;

/// <summary>
/// Information about the supported features of an <see cref="IWebApplicationInstance"/> implementation.
/// </summary>
/// <param name="Services">
/// Indicates whether the application instance supports access to the service provider. If <see langword="true"/>, <see
/// cref="IWebApplicationInstance.Services"/> can be used.
/// </param>
/// <param name="LifecycleOperations">
/// Indicates whether the application instance can be paused and resumed. If <see langword="true"/>, <see
/// cref="IWebApplicationInstance.PauseAsync"/>, <see cref="IWebApplicationInstance.ResumeAsync"/> and <see
/// cref="IWebApplicationInstance.TakeSnapshotAsync"/> can be used.
/// </param>
/// <param name="Logs">
/// Indicates whether the application instance supports access to the logs. If <see langword="true"/>, <see
/// cref="IWebApplicationInstance.GetLogsAsync"/> can be used (otherwise it should always return an empty collection).
/// </param>
public record WebApplicationInstanceSupports(
    bool Services,
    bool LifecycleOperations,
    bool Logs);
