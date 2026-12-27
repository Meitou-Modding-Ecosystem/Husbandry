using Husbandry.Network;
using Meitou.Data.Ui;
using Meitou.Game.Ui;

namespace Husbandry.Tests;

/// <summary>
/// The Hitching Post's animal list sits on the overlay's Popup layer, so it is drawn over the HUD and takes the clicks before the HUD's buttons
/// under it.
/// </summary>
public sealed class HitchingPostWindowTests
{
    const int ScreenWidth = 1280, ScreenHeight = 720;

    [Fact]
    public void The_window_takes_clicks_over_the_hud()
    {
        var window = new HitchingPostWindow(() => HusbandryView.Empty);
        var host = new UiHost();
        host.Register(window);
        window.Toggle("12-zone3.4-INGAME", HusbandryData.HitchCapacity);

        var controls = host.Arrange(UiMode.Meitou, ScreenWidth, ScreenHeight, new UiBindings(),
            new Dictionary<string, UiRect> { [UiSlots.Overlay] = new(0, 0, ScreenWidth, ScreenHeight) });

        Assert.Contains(controls, c => c.Caption == "Close");
        Assert.All(controls, c => Assert.Equal(UiOverlayLayer.Popup, UiHost.LayerOf(c)));
    }
}
