using System.Drawing;
using System.Reflection;
using CyberSnap.Models;
using CyberSnap.UI;
using CyberSnap.UI.Editor;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;

internal static partial class Program
{
    /// <summary>
    /// The annotation editor is WinForms with its own custom-painted chrome. Its
    /// palette has to read the same Theme tokens as the WPF windows and repaint
    /// live when the user changes the accent tint or the app theme, instead of
    /// staying on the default cyan.
    /// </summary>
    private static void CheckEditorTint()
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        try
        {
            foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Grayscale, AppThemeMode.Light })
            {
                Theme.SetMode(mode);
                foreach (var tint in Tints.All)
                {
                    Theme.SetTint(tint.Id);
                    var expectedAccent = mode == AppThemeMode.Light ? tint.Light : tint.Dark;
                    AssertColor($"{tint.Id}/{mode} accent", EditorColors.Accent, expectedAccent, false);
                    AssertColor($"{tint.Id}/{mode} pressed accent", EditorColors.AccentPressed,
                        Theme.AccentPrimaryPressed, false);
                    AssertColor($"{tint.Id}/{mode} border", EditorColors.Border, Theme.Border, false);
                    AssertColor($"{tint.Id}/{mode} subtle border", EditorColors.BorderSubtle, Theme.BorderSubtle, false);
                    AssertColor($"{tint.Id}/{mode} window border", EditorColors.WindowBorder, Theme.WindowBorder, false);
                    AssertColor($"{tint.Id}/{mode} primary background", EditorColors.BgPrimary, Theme.BgPrimary, false);
                    AssertColor($"{tint.Id}/{mode} secondary background", EditorColors.BgSecondary, Theme.BgSecondary, false);
                    AssertColor($"{tint.Id}/{mode} card", EditorColors.BgCard, Theme.BgCard, false);
                    AssertColor($"{tint.Id}/{mode} hover", EditorColors.BgHover, Theme.BgHover, false);
                    AssertColor($"{tint.Id}/{mode} primary text", EditorColors.TextPrimary, Theme.TextPrimary, false);
                    AssertColor($"{tint.Id}/{mode} secondary text", EditorColors.TextSecondary, Theme.TextSecondary, false);
                    AssertColor($"{tint.Id}/{mode} muted text", EditorColors.TextMuted, Theme.TextMuted, false);
                    AssertColor($"{tint.Id}/{mode} title bar", EditorColors.TitleBar, Theme.BgPrimary, false);
                }
            }
            Assert(EditorColors.CanvasBg == Color.FromArgb(240, 242, 248),
                "the neutral canvas surround stays neutral in the light theme");

            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint("violet");
            using var bitmap = new Bitmap(128, 128);
            using var editor = new EditorForm(bitmap);
            var close = typeof(EditorForm).GetMethod("OnFormClosing",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!
                .CreateDelegate<Forms.FormClosingEventHandler>(editor);
            editor.FormClosing -= close;
            try
            {
                editor.Show();
                Pump();
                AwaitCondition(() => editor.Visible && editor.Opacity == 1, "Editor did not finish opening");

                var titleButton = GetField<Forms.Button>(editor, "_editorTitleButton");
                var toolbar = GetField<Forms.Panel>(editor, "_toolbarPanel");
                AssertColor("opened editor background uses the dark theme token", editor.BackColor, Theme.BgPrimary);
                AssertColor("opened editor title uses the dark theme token", titleButton.ForeColor, Theme.TextPrimary);
                AssertColor("opened editor toolbar uses the theme token", toolbar.BackColor, Theme.BgSecondary);
                AssertColor("opened editor accent is violet", EditorColors.Accent, Tints.Resolve("violet").Dark);

                Assert(Field(editor, "_burgerMenu") is Forms.ContextMenuStrip,
                    "the editor caches its context menu before a tint change");
                Theme.SetTint("amber");
                Pump();
                Assert(GetField<Forms.ContextMenuStrip?>(editor, "_burgerMenu") is null,
                    "changing the accent tint refreshes an open editor without a manual ApplyTheme call");
                AssertColor("the refreshed editor accent follows the new tint", EditorColors.Accent,
                    Tints.Resolve("amber").Dark);

                Theme.SetMode(AppThemeMode.Light);
                Pump();
                AssertColor("switching the app theme repaints the open editor background", editor.BackColor,
                    Theme.BgPrimary);
                AssertColor("switching the app theme repaints the open editor title", titleButton.ForeColor,
                    Theme.TextPrimary);
                AssertColor("switching the app theme repaints the open editor toolbar", toolbar.BackColor,
                    Theme.BgSecondary);
                AssertColor("the light editor keeps the active tint's darkened accent", EditorColors.Accent,
                    Tints.Resolve("amber").Light);

                Assert(EditorColors.CanvasBg == Color.FromArgb(240, 242, 248),
                    "the neutral canvas surround keeps its own light color while the accent follows the tint");
            }
            finally
            {
                editor.Close();
                Pump();
            }
        }
        finally
        {
            Theme.SetMode(AppThemeMode.Dark);
            Theme.SetTint(Tints.DefaultId);
        }
    }

    private static void AssertColor(string label, Color actual, MediaColor expected, bool announce = true)
    {
        AssertColor(label, actual, Color.FromArgb(expected.A, expected.R, expected.G, expected.B), announce);
    }

    private static void AssertColor(string label, Color actual, Color expected, bool announce = true)
    {
        Assert(actual.ToArgb() == expected.ToArgb(),
            $"{label} matches the theme token (actual {actual}, expected {expected})", announce);
    }
}
