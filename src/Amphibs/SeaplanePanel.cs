using Noesis;
using SeaPower;
using SeapowerUI;
using UI;
using UnityEngine;
using static UI.NativeUi;

namespace Amphibs;

internal sealed class SeaplanePanel : MonoBehaviour
{
    private readonly UnitStatusPage page = new(0x5342, "Seaplane");
    private float refreshAt;

    private void Update()
    {
        if (Time.realtimeSinceStartup < refreshAt) return;
        refreshAt = Time.realtimeSinceStartup + 0.2f;
        var unit = Singleton<RenderPosition>.InstanceExists()
            ? Singleton<RenderPosition>.Instance.getSelectedObject() as Aircraft : null;
        var plane = unit != null && unit._taskforce != null && unit.IsPlayerUnit && !unit.IsDestroyed ? Seaplane.For(unit) : null;
        page.Refresh(MainGameView.Instance, Globals._mainGameViewModel?.UnitStatus, plane != null);
        if (plane != null) page.SetContent(plane, Build);
        page.RefreshContent();
    }

    private static (FrameworkElement, Action) Build(Seaplane plane)
    {
        var status = Text("");
        var action = Button("LAND ON WATER", plane.Command, primary: true);
        action.Name = "AmphibsWaterAction";
        var left = Button($"Port {plane.TurnStep:0.##}°", () => plane.Turn(-plane.TurnStep));
        var right = Button($"Starboard {plane.TurnStep:0.##}°", () => plane.Turn(plane.TurnStep));
        var content = Stack(status, Wrap(action, left, right));
        content.Margin = new Thickness(10);
        content.DataContext = content;
        return (content, Refresh);

        void Refresh()
        {
            var (label, hint) = plane.Phase switch
            {
                WaterPhase.Approach => ("GO AROUND", "Descending for a water landing"),
                WaterPhase.Runout => ("STOPPING", "Slowing on the water"),
                WaterPhase.Afloat => ("TAKE OFF", "Afloat · turn to choose your takeoff heading"),
                WaterPhase.Takeoff => ("ABORT TAKEOFF", "Accelerating on the water"),
                WaterPhase.Climb => ("CLIMBING", "Climbing to resume normal flight"),
                _ => ("LAND ON WATER", "Line up over open water on your current heading")
            };
            string warning = plane.SeaStateWarning;
            status.Text = !plane.Available ? "Requires an independent aircraft under player control" :
                warning.Length > 0 ? warning :
                plane.Message.Length > 0 ? plane.Message : hint;
            action.Content = label;
            action.IsEnabled = plane.Available && warning.Length == 0 && plane.Phase is not (WaterPhase.Runout or WaterPhase.Climb);
            left.Visibility = right.Visibility = plane.Phase == WaterPhase.Afloat ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnDestroy() => page.Dispose();
}
