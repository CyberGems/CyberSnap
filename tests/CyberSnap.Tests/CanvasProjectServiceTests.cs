using System.Drawing;
using System.IO;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Tests;

public class CanvasProjectServiceTests
{
    [Fact]
    public void SaveProjectOverwritesWithoutLeavingTemporaryFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), "CyberSnap-project-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "capture.csnp");
            using (var bitmap = new Bitmap(24, 18))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.Clear(Color.SteelBlue);
                CanvasProjectService.SaveProject(path, bitmap, new List<Annotation>(), [12.5f], [7.25f]);
            }

            using (var bitmap = new Bitmap(32, 20))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.Clear(Color.OrangeRed);
                CanvasProjectService.SaveProject(
                    path,
                    bitmap,
                    [new TextAnnotation(new Point(4, 5), "atomic", 16f, Color.Black, false, false, false, false, false, "Segoe UI")],
                    [30f],
                    [16f]);
            }

            var (loaded, data) = CanvasProjectService.LoadProject(path);
            using (loaded)
            {
                Assert.Equal(32, loaded.Width);
                Assert.Equal(20, loaded.Height);
                Assert.Equal("atomic", Assert.IsType<TextAnnotation>(Assert.Single(data.Annotations)).Text);
                Assert.Equal([30f], data.HorizontalGuides);
                Assert.Equal([16f], data.VerticalGuides);
            }

            Assert.Equal([path], Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FailedSaveProjectPreservesTheExistingProject()
    {
        string directory = Path.Combine(Path.GetTempPath(), "CyberSnap-project-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "capture.csnp");
            using (var bitmap = new Bitmap(16, 16))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.Clear(Color.SteelBlue);
                CanvasProjectService.SaveProject(path, bitmap, new List<Annotation>(), [11f], [22f]);
            }
            byte[] original = File.ReadAllBytes(path);

            var disposedBitmap = new Bitmap(16, 16);
            disposedBitmap.Dispose();
            Assert.ThrowsAny<Exception>(() =>
                CanvasProjectService.SaveProject(path, disposedBitmap, new List<Annotation>(), [], []));

            Assert.Equal(original, File.ReadAllBytes(path));
            Assert.Equal([path], Directory.GetFiles(directory));
            var (loaded, data) = CanvasProjectService.LoadProject(path);
            using (loaded)
            {
                Assert.Equal(16, loaded.Width);
                Assert.Equal([11f], data.HorizontalGuides);
                Assert.Equal([22f], data.VerticalGuides);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
