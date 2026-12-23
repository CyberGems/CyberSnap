using System.Reflection;
using System.Runtime.InteropServices;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.UI.Controls;
using CyberSnap.UI.Editor;
using Forms = System.Windows.Forms;

// Runtime verification for the off-screen inline TextBox IME composition window.
// The machine may not have a CJK IME installed, so this exercises the real Win32
// imm32 composition-window API on the actual inline field HWND and checks that
// editor key routing leaves composition keys and messages alone.
internal static partial class Program
{
    private const int CfsPoint = 0x0002;
    private const uint WmImeStartComposition = 0x0286;
    private const uint WmImeEndComposition = 0x0287;

    [StructLayout(LayoutKind.Sequential)]
    private struct ImeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ImeCompositionForm
    {
        public int dwStyle;
        public System.Drawing.Point ptCurrentPos;
        public ImeRect rcArea;
    }

    [DllImport("imm32.dll", EntryPoint = "ImmGetContext")]
    private static extern IntPtr ImeImmGetContext(IntPtr hWnd);

    [DllImport("imm32.dll", EntryPoint = "ImmReleaseContext")]
    private static extern bool ImeImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

    [DllImport("imm32.dll", EntryPoint = "ImmGetCompositionWindow")]
    private static extern bool ImeImmGetCompositionWindow(IntPtr hIMC, ref ImeCompositionForm form);

    private static void CheckEditorImeComposition(EditorForm editor, AnnotationCanvas canvas)
    {
        float originalMaxWidth = canvas.TextMaxWidth;
        var originalAlign = (TextHAlign)Field(canvas, "_textAlign")!;
        try
        {
            canvas.TextMaxWidth = 160f;
            canvas.ActiveTool = AnnotationCanvas.CanvasTool.Text;
            string cjk = "中文没有空格的测试文本 https://example.com/" + new string('x', 80) + " 结尾";
            var begin = typeof(AnnotationCanvas).GetMethod("BeginInlineText", BindingFlags.Instance | BindingFlags.NonPublic)!;
            begin.Invoke(canvas, new object[] { new System.Drawing.Point(20, 20), cjk });
            Pump();
            Assert(canvas.IsEditingText, "IME composition check enters inline text editing");

            var box = (Forms.TextBox)Field(canvas, "_inlineTextBox")!;
            if (!box.IsHandleCreated) box.CreateControl();
            Assert(box.IsHandleCreated, "the inline text box owns a real Win32 handle");

            var origin = (System.Drawing.Point)Field(canvas, "_inlineTextOrigin")!;
            float fontSize = (float)Field(canvas, "_textFontSize")!;
            string fontFamily = (string)Field(canvas, "_textFontFamily")!;
            bool bold = (bool)Field(canvas, "_textBold")!;
            bool italic = (bool)Field(canvas, "_textItalic")!;

            ImeCompositionForm ComposeAt(TextHAlign align, int caretIndex)
            {
                SetField(canvas, "_textAlign", align);
                box.SelectionStart = caretIndex;
                box.SelectionLength = 0;
                Call(canvas, "PositionInlineIme");
                Pump();

                var caretImage = TextAnnotationPainter.GetCaretPoint(
                    origin, box.Text, caretIndex, fontSize, fontFamily, bold, italic, 160f, align);
                var caretClient = (System.Drawing.PointF)Call(canvas, "ImageToScreenF", caretImage)!;
                var caretScreen = canvas.PointToScreen(System.Drawing.Point.Round(caretClient));
                var fieldOrigin = box.PointToScreen(System.Drawing.Point.Empty);
                System.Drawing.Point expected = new(
                    caretScreen.X - fieldOrigin.X,
                    caretScreen.Y - fieldOrigin.Y);

                var hImc = ImeImmGetContext(box.Handle);
                Assert(hImc != IntPtr.Zero, "Win32 returns an input method context for the inline field");
                try
                {
                    var form = new ImeCompositionForm();
                    Assert(ImeImmGetCompositionWindow(hImc, ref form),
                        "Win32 exposes the composition window set by PositionInlineIme");
                    Assert(form.dwStyle == CfsPoint,
                        $"composition window uses CFS_POINT (got {form.dwStyle})");
                    Assert(Math.Abs(form.ptCurrentPos.X - expected.X) <= 1
                            && Math.Abs(form.ptCurrentPos.Y - expected.Y) <= 1,
                        $"composition window follows the painted caret for align={align}, caret={caretIndex}"
                            + $" (actual={form.ptCurrentPos}, expected={expected})");
                    Assert(form.ptCurrentPos.X > 60,
                        "composition window is placed near the visible caret, not the off-screen field");
                    return form;
                }
                finally
                {
                    ImeImmReleaseContext(box.Handle, hImc);
                }
            }

            var leftStart = ComposeAt(TextHAlign.Left, 0);
            var leftWrapped = ComposeAt(TextHAlign.Left, 45);
            Assert(Math.Abs(leftWrapped.ptCurrentPos.Y - leftStart.ptCurrentPos.Y) > 10,
                "composition window moves vertically to the soft-wrapped line");
            var leftEnd = ComposeAt(TextHAlign.Left, cjk.Length);
            var centerEnd = ComposeAt(TextHAlign.Center, cjk.Length);
            Assert(Math.Abs(centerEnd.ptCurrentPos.X - leftEnd.ptCurrentPos.X) > 10,
                "composition window follows the centered alignment of a short final line");
            var rightEnd = ComposeAt(TextHAlign.Right, cjk.Length);
            Assert(rightEnd.ptCurrentPos.X > centerEnd.ptCurrentPos.X + 10,
                "composition window follows the right alignment of the final caret");

            // Composition keystrokes and IME messages must not be stolen by editor shortcuts.
            var processCmdKey = typeof(EditorForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            bool cmdHandled = (bool)processCmdKey.Invoke(editor, new object[] { new Forms.Message(), Forms.Keys.ProcessKey })!;
            Assert(!cmdHandled, "VK_PROCESSKEY is not consumed by the editor command preview");

            var processKeyPreview = typeof(EditorForm).GetMethod("ProcessKeyPreview", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var imeMsg = new Forms.Message { Msg = 0x0100, WParam = (IntPtr)(int)Forms.Keys.ProcessKey };
            bool previewHandled = (bool)processKeyPreview.Invoke(editor, new object[] { imeMsg })!;
            Assert(!previewHandled && canvas.IsEditingText && canvas.ActiveTool == AnnotationCanvas.CanvasTool.Text,
                "VK_PROCESSKEY leaves inline editing and the Text tool active");

            SendMessageW(canvas.Handle, 0x0100, (IntPtr)(int)Forms.Keys.ProcessKey, IntPtr.Zero);
            Assert(canvas.IsEditingText && canvas.ActiveTool == AnnotationCanvas.CanvasTool.Text,
                "canvas key handling does not end composition or switch tools");

            SendMessageW(box.Handle, WmImeStartComposition, IntPtr.Zero, IntPtr.Zero);
            SendMessageW(box.Handle, WmImeEndComposition, IntPtr.Zero, IntPtr.Zero);
            Assert(canvas.IsEditingText && box.IsHandleCreated && !box.IsDisposed,
                "WM_IME_STARTCOMPOSITION and WM_IME_ENDCOMPOSITION keep the inline field alive");
        }
        finally
        {
            if (canvas.IsEditingText)
                Call(canvas, "CommitOrCancelInlineText", false);
            SetField(canvas, "_textAlign", originalAlign);
            canvas.TextMaxWidth = originalMaxWidth;
            Pump();
        }
    }
}
