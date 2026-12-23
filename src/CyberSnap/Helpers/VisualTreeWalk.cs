using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CyberSnap.Helpers;

/// <summary>
/// Safe parent walk for WPF event origins that may start on a non-Visual ContentElement such as a Run.
/// </summary>
internal static class VisualTreeWalk
{
    public static DependencyObject? GetParent(DependencyObject? element)
    {
        if (element is null)
            return null;

        if (element is Visual || element is Visual3D)
            return VisualTreeHelper.GetParent(element);

        return LogicalTreeHelper.GetParent(element);
    }
}
