using System.Windows.Forms;
using CyberSnap.Services;

namespace CyberSnap.Helpers;

public static class HelpMenuRendererWinForms
{
    public static ToolStripMenuItem CreateHelpMenu(HelpMenuContext context,
        IReadOnlyList<HelpMenuExtra>? extras = null, bool lazy = false)
    {
        var helpItem = WindowsMenuRenderer.Submenu(
            LocalizationService.Translate(HelpMenuCatalog.HelpLabelKey),
            showImages: true, iconId: HelpMenuCatalog.HelpIconId);
        helpItem.ToolTipText = string.Empty;

        if (!lazy)
        {
            PopulateItems(helpItem, context, extras);
            WindowsMenuRenderer.NormalizeDropDownWidths(helpItem);
            return helpItem;
        }

        // Keep the submenu arrow available before its contents have been built.
        helpItem.DropDownItems.Add(new ToolStripSeparator());
        bool populated = false;
        helpItem.DropDownOpening += (_, _) =>
        {
            if (populated) return;
            helpItem.DropDown.SuspendLayout();
            try
            {
                var previousItems = helpItem.DropDownItems.Cast<ToolStripItem>().ToArray();
                helpItem.DropDownItems.Clear();
                foreach (var previous in previousItems) previous.Dispose();
                PopulateItems(helpItem, context, extras);
                WindowsMenuRenderer.NormalizeDropDownWidths(helpItem);
                populated = true;
            }
            finally { helpItem.DropDown.ResumeLayout(true); }
        };
        return helpItem;
    }

    private static void PopulateItems(ToolStripMenuItem helpItem, HelpMenuContext context,
        IReadOnlyList<HelpMenuExtra>? extras)
    {
        var items = helpItem.DropDownItems;
        if (extras is { Count: > 0 })
        {
            foreach (var extra in extras)
            {
                var extraItem = WindowsMenuRenderer.Item(extra.LabelKey, iconId: extra.IconId, noEllipsis: true);
                extraItem.ToolTipText = string.Empty;
                extraItem.Click += (_, _) => HelpMenuActions.Execute(extra, context);
                items.Add(extraItem);
            }
            items.Add(new ToolStripSeparator());
        }

        foreach (var entry in HelpMenuCatalog.More)
        {
            if (entry.SeparatorBefore)
                items.Add(new ToolStripSeparator());
            var item = WindowsMenuRenderer.Item(
                entry.LabelKey, shortcut: entry.Shortcut, iconId: entry.IconId, noEllipsis: true);
            item.ToolTipText = string.Empty;
            item.Click += (_, _) => HelpMenuActions.Execute(entry, context);
            items.Add(item);
        }
    }
}
