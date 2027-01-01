using System.Windows;
using System.Windows.Controls.Primitives;

namespace Wamp.Controls;

/// <summary>
/// Places WPF ToolTips centered directly above the hovered target element
/// (falling back to centered below if near the top edge of the screen).
/// </summary>
public static class TooltipPlacement
{
    public static CustomPopupPlacementCallback CenteredAbove { get; } = (popupSize, targetSize, _) =>
    {
        double centerX = (targetSize.Width - popupSize.Width) * 0.5;
        var above = new CustomPopupPlacement(new Point(centerX, -popupSize.Height - 2.0), PopupPrimaryAxis.Horizontal);
        var below = new CustomPopupPlacement(new Point(centerX, targetSize.Height + 2.0), PopupPrimaryAxis.Horizontal);
        return [above, below];
    };
}
