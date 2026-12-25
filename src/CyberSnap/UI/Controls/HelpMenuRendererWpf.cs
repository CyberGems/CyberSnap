using System.Windows;
using System.Windows.Controls;
using CyberSnap.Helpers;
using CyberSnap.Services;

namespace CyberSnap.UI.Controls;

public static class HelpMenuRendererWpf
{
    public static MenuItem CreateHelpMenu(HelpMenuContext context,
        IReadOnlyList<HelpMenuExtra>? extras = null)
    {
        var helpItem = new MenuItem
        {
            Header = LocalizationService.Translate(HelpMenuCatalog.HelpLabelKey),
            Icon = FluentIcons.CreateWpfMenuIcon(HelpMenuCatalog.HelpIconId)
        };
        helpItem.SetResourceReference(FrameworkElement.StyleProperty, "HistoryActionsMenuItem");
        helpItem.SetResourceReference(MenuItem.ItemContainerStyleProperty, "HistoryActionsMenuItem");

        if (extras is { Count: > 0 })
        {
            foreach (var extra in extras)
            {
                var extraItem = new MenuItem
                {
                    Header = LocalizationService.Translate(extra.LabelKey),
                    Icon = FluentIcons.CreateWpfMenuIcon(extra.IconId)
                };
                extraItem.Click += (_, _) => HelpMenuActions.Execute(extra, context);
                helpItem.Items.Add(extraItem);
            }
            helpItem.Items.Add(new Separator());
        }

        foreach (var entry in HelpMenuCatalog.More)
        {
            if (entry.SeparatorBefore)
                helpItem.Items.Add(new Separator());
            var item = new MenuItem
            {
                Header = LocalizationService.Translate(entry.LabelKey),
                Icon = FluentIcons.CreateWpfMenuIcon(entry.IconId)
            };
            if (entry.Action == HelpMenuAction.KeyboardShortcuts)
                item.InputGestureText = "Ctrl+/";
            else if (!string.IsNullOrWhiteSpace(entry.Shortcut))
                item.InputGestureText = entry.Shortcut;
            item.Click += (_, _) => HelpMenuActions.Execute(entry, context);
            helpItem.Items.Add(item);
        }

        return helpItem;
    }
}
