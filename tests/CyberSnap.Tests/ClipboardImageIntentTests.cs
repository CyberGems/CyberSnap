using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using CyberSnap.Services;
using DataFormats = System.Windows.Forms.DataFormats;

namespace CyberSnap.Tests;

public sealed class ClipboardImageIntentTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ImagePayloadDeclaresIntentAndPreservesEveryRepresentation(bool includeDib, bool includeFile)
    {
        RunSta(() =>
        {
            using var bitmap = new Bitmap(2, 1, PixelFormat.Format32bppArgb);
            bitmap.SetPixel(0, 0, Color.FromArgb(255, 20, 40, 60));
            bitmap.SetPixel(1, 0, Color.FromArgb(128, 0, 255, 0));
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            string path = Path.Combine(Path.GetTempPath(), $"cybersnap-intent-{Guid.NewGuid():N}.png");
            try
            {
                if (includeFile) File.WriteAllBytes(path, png.ToArray());
                var data = ClipboardService.CreateImageDataObject(bitmap, png, includeFile ? path : null, includeDib);
                Assert.Equal("CyberSnap.CaptureImage", ClipboardService.CaptureImageFormat);
                Assert.True(data.GetDataPresent(ClipboardService.CaptureImageFormat, false));
                Assert.Equal(new byte[] { 1 }, ReadData<MemoryStream>(data, ClipboardService.CaptureImageFormat).ToArray());
                AssertNativeMarker(data);
                Assert.True(data.GetDataPresent("PNG", false));
                Assert.True(data.GetDataPresent(DataFormats.Bitmap, false));
                Assert.Equal(includeDib, data.GetDataPresent(DataFormats.Dib, false));
                Assert.Equal(includeFile, data.GetDataPresent(DataFormats.FileDrop, false));
                using var decoded = new Bitmap(ReadData<MemoryStream>(data, "PNG"));
                Assert.Equal(bitmap.Size, decoded.Size);
                Assert.Equal(bitmap.GetPixel(0, 0).ToArgb(), decoded.GetPixel(0, 0).ToArgb());
                Assert.Equal(bitmap.GetPixel(1, 0).ToArgb(), decoded.GetPixel(1, 0).ToArgb());
                if (includeFile)
                {
                    Assert.Equal(new[] { path }, ReadData<string[]>(data, DataFormats.FileDrop));
                    Assert.Equal(new byte[] { 1, 0, 0, 0 }, ReadData<MemoryStream>(data, "Preferred DropEffect").ToArray());
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        });
    }

    [Theory]
    [InlineData("capture.png")]
    [InlineData("document.txt")]
    public void DeliberateFileCopiesNeverDeclareImageIntent(string name)
    {
        RunSta(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), name);
            var data = ClipboardService.CreateFileDataObject(path);
            Assert.Equal(new[] { path }, ReadData<string[]>(data, DataFormats.FileDrop));
            Assert.False(data.GetDataPresent(ClipboardService.CaptureImageFormat, false));
            Assert.False(data.GetDataPresent("PNG", false));
            Assert.False(data.GetDataPresent(DataFormats.Bitmap, false));
            Assert.Equal(new byte[] { 1, 0, 0, 0 }, ReadData<MemoryStream>(data, "Preferred DropEffect").ToArray());
        });
    }

    private static void AssertNativeMarker(System.Windows.Forms.DataObject data)
    {
        // Exercise the HGLOBAL representation Windows consumers receive without writing the clipboard.
        var format = new FORMATETC
        {
            cfFormat = unchecked((short)DataFormats.GetFormat(ClipboardService.CaptureImageFormat).Id),
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL
        };
        var native = (IDataObject)data;
        Assert.Equal(0, native.QueryGetData(ref format));
        native.GetData(ref format, out var medium);
        try
        {
            Assert.Equal(TYMED.TYMED_HGLOBAL, medium.tymed);
            IntPtr pointer = GlobalLock(medium.unionmember);
            Assert.NotEqual(IntPtr.Zero, pointer);
            try { Assert.Equal(1, Marshal.ReadByte(pointer)); }
            finally { GlobalUnlock(medium.unionmember); }
        }
        finally { ReleaseStgMedium(ref medium); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    private static T ReadData<T>(System.Windows.Forms.DataObject data, string format) where T : class
    {
        Assert.True(data.TryGetData<T>(format, autoConvert: false, out var value));
        return Assert.IsType<T>(value);
    }

    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "Clipboard payload checks must finish without a desktop interaction.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
