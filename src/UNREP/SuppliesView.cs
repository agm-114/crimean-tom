using Noesis;
using SeaPower;
using static UI.NativeUi;

namespace UNREP;

internal class SuppliesView
{
    internal FrameworkElement Content { get; }
    private readonly Action refresh;
    internal void Refresh() => refresh();

    internal SuppliesView(Vessel ship)
    {
        var policy = SupplyPolicy.For(ship);
        var expanded = new HashSet<string>();
        InventorySummary[] sections = [];
        string structure = SupplyInventory.Structure(ship), search = "";
        var table = Table("SupplyInventory", ContentColumn("Item", nameof(SupplyStock.ItemLabel), 225),
            TextColumn("Location", nameof(SupplyStock.LocationLabel), 195),
            NumericColumn("Quantity / capacity", nameof(SupplyStock.Amount), 218),
            NumericColumn("Use / production", nameof(SupplyStock.Rate), 140),
            NumericColumn("Minimum retained", nameof(SupplyStock.Retained), 140));
        UseLedgerRows(table, nameof(SupplyStock.IsSummary));
        EnableRowDisclosure<SupplyStock>(table, row => row.ItemLabel as ToggleButton);
        var unrep = Check("Enable UNREP", policy.Unrep, enabled => policy.Enable(ship, false, enabled));
        unrep.Name = "EnableUnrep";
        var vertrep = Check("Enable VERTREP", policy.Vertrep, enabled => policy.Enable(ship, true, enabled));
        vertrep.Name = "EnableVertrep";
        var minimum = Entry("0");
        minimum.Name = "SupplyMinimum";
        minimum.MinWidth = 130;
        minimum.IsEnabled = false;
        var message = Text("");
        var reserve = Text("");
        reserve.Name = "SupplyMinimumStatus";
        var apply = Button("SET MINIMUM", () =>
        {
            if (table.SelectedItem is not SupplyStock stock || !stock.CanChange) return;
            if (!double.TryParse(minimum.Text, out double value) || !double.IsFinite(value)
                || value < 0 || value > 1e9 || stock.Whole && value != Math.Floor(value))
            { message.Text = "Enter a nonnegative quantity up to 1,000,000,000. Counted supplies use whole units."; return; }
            policy.SetMinimum(stock.Key, value);
            message.Text = "";
        }, primary: true);
        apply.Name = "SetSupplyMinimum";
        table.SelectionChanged += (_, _) =>
        {
            var stock = table.SelectedItem as SupplyStock;
            message.Text = "";
            minimum.IsEnabled = apply.IsEnabled = stock?.CanChange == true;
            minimum.Text = stock == null ? "0" : policy.Minimum(stock.Key).ToString(System.Globalization.CultureInfo.CurrentCulture);
        };
        void Rebuild()
        {
            var stocks = SupplyInventory.Stacked(ship, includeDisabled: true, byLocation: true);
            sections = InventorySummary.Sections(stocks);
            foreach (var section in sections) Bind(section, 0);
        }

        void Bind(InventorySummary parent, int depth)
        {
            var toggle = Disclosure(parent.Name, expanded.Contains(parent.Key), open =>
            {
                if (open) expanded.Add(parent.Key);
                else expanded.Remove(parent.Key);
                Filter();
            });
            toggle.Name = "Toggle" + new string(parent.Key.Where(char.IsLetterOrDigit).ToArray());
            toggle.Margin = new Thickness(8 + 15 * depth, 0, 0, 0);
            parent.ItemLabel = toggle;
            foreach (var child in parent.Children)
            {
                if (child is InventorySummary summary) Bind(summary, depth + 1);
                else
                {
                    child.LabelIsLocation = parent.ByLocation;
                    var label = Text(parent.ByLocation ? child.Location : child.Name);
                    label.Margin = new Thickness(8 + (depth + 1) * 15, 0, 0, 0);
                    child.ItemLabel = label;
                }
            }
        }

        void Filter()
        {
            var visible = new List<SupplyStock>();
            foreach (var section in sections) Add(section, false);
            SyncSelection(table, visible, stock => (stock.Key, stock.Category, stock.Name, stock.Location, stock.CanChange));

            void Add(SupplyStock row, bool parentMatches)
            {
                if (row is InventorySummary summary)
                {
                    if (!summary.Stocks.Any(stock => stock.Visible)) return;
                    if (search.Length == 0)
                    {
                        visible.Add(row);
                        if (!expanded.Contains(row.Key)) return;
                    }
                    foreach (var child in summary.Children)
                        Add(child, parentMatches || summary.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
                }
                else if (row.Visible && (parentMatches || search.Length == 0 ||
                    $"{row.Name} {row.Location} {row.Category} {row.Key}".Contains(search, StringComparison.OrdinalIgnoreCase)))
                    visible.Add(row);
            }
        }
        Rebuild();
        var find = Entry("", value => { search = value.Trim(); Filter(); });
        find.Name = "SupplySearch";
        var header = Stack(Wrap(unrep, vertrep), Labelled("Search", find));
        var footer = Stack(FormRow("Minimum retained", Wrap(minimum, apply)), reserve, message);
        Content = FillPanel("SuppliesPanel", 8, header, table, footer, minimumBodyHeight: 100);
        refresh = () =>
        {
            string updated = SupplyInventory.Structure(ship);
            if (structure != updated)
            {
                structure = updated;
                Rebuild();
            }
            foreach (SupplyStock row in table.Items) row.Refresh();
            Filter();
            apply.IsEnabled = table.SelectedItem is SupplyStock { CanChange: true };
            reserve.Text = table.SelectedItem is SupplyStock selected && selected.CanChange
                ? $"Available to send: {SupplyPolicy.Available(ship, selected):N0} {selected.Unit}"
                : "";
        };
        Filter();
    }
}
