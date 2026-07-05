using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Application.Interfaces;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/admin/settings")]
[Authorize(Roles = "Admin")]
public class SettingsController : ControllerBase
{
    private readonly IShopSettingsService _shopSettings;

    public SettingsController(IShopSettingsService shopSettings)
    {
        _shopSettings = shopSettings;
    }

    [HttpGet]
    public async Task<ActionResult<ShopSettingsDto>> Get(CancellationToken cancellationToken)
    {
        return Ok(await _shopSettings.GetAsync(cancellationToken));
    }

    [HttpPut]
    public async Task<ActionResult<ShopSettingsDto>> Update(
        [FromBody] UpdateShopSettingsDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _shopSettings.UpdateAsync(dto, cancellationToken));
    }
}
