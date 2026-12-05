using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lombiq.Tests.UI.Shortcuts.Controllers;

[AllowAnonymous]
public class InputTestController : Controller
{
    public IActionResult NumericFields() => View();
}
