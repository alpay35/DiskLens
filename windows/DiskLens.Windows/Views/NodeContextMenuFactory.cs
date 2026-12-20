using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DiskLens.Models;

namespace DiskLens.Views;

public static class NodeContextMenuFactory
{
    public static ContextMenu Create(DiskNode node, DiskVisualizationActions actions)
    {
        var menu = new ContextMenu();

        var header = new MenuItem
        {
            Header = $"{node.Name}  ({DiskNode.FormatBytes(node.Size)})",
            IsEnabled = false,
            FontWeight = FontWeights.SemiBold
        };
        menu.Items.Add(header);
        menu.Items.Add(new Separator());

        if (node.IsDirectory && node.Children.Count > 0)
        {
            var enterItem = new MenuItem { Header = "Klasörün İçine Gir" };
            enterItem.Click += (_, _) => actions.OnDrillDown(node);
            menu.Items.Add(enterItem);
        }

        var revealItem = new MenuItem { Header = "Explorer'da Göster" };
        revealItem.Click += (_, _) => actions.OnRevealInExplorer(node);
        menu.Items.Add(revealItem);

        var copyItem = new MenuItem { Header = "Yolu Kopyala" };
        copyItem.Click += (_, _) => actions.OnCopyPath(node);
        menu.Items.Add(copyItem);

        var moveItem = new MenuItem { Header = "Başka Klasöre Taşı..." };
        moveItem.Click += (_, _) => actions.OnMoveItem(node);
        menu.Items.Add(moveItem);

        menu.Items.Add(new Separator());

        var deleteItem = new MenuItem
        {
            Header = "Geri Dönüşüm Kutusuna Taşı (Sil)",
            Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
            FontWeight = FontWeights.SemiBold
        };
        deleteItem.Click += (_, _) => actions.OnTrashItem(node);
        menu.Items.Add(deleteItem);

        return menu;
    }
}
