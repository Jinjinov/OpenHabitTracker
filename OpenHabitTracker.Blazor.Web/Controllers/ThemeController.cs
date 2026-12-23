using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenHabitTracker.Data;
using OpenHabitTracker.Dto;

namespace OpenHabitTracker.Blazor.Web.Controllers;

// The one custom theme of the instance, which every signed-in user can replace or remove,
// in the same file the server's own pages load.
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[ApiController]
[IgnoreAntiforgeryToken]
[Route("api/[controller]")]
public class ThemeController(IEnumerable<ICustomThemeStore> stores) : ControllerBase
{
    private readonly ICustomThemeStore _store = stores.First(x => x.DataLocation == DataLocation.Local);

    [HttpGet]
    [EndpointName("GetTheme")]
    public async Task<ActionResult<CustomThemeDto>> GetTheme()
    {
        return Ok(new CustomThemeDto { Css = await _store.Load() });
    }

    [HttpPut]
    [EndpointName("SaveTheme")]
    public async Task<ActionResult> SaveTheme([FromBody] CustomThemeDto theme)
    {
        if (CustomThemeLimits.IsEmpty(theme.Css) || CustomThemeLimits.IsTooLarge(theme.Css!))
            return BadRequest();

        await _store.Save(theme.Css!);

        return Ok();
    }

    [HttpDelete]
    [EndpointName("DeleteTheme")]
    public async Task<ActionResult> DeleteTheme()
    {
        await _store.Delete();

        return Ok();
    }
}
