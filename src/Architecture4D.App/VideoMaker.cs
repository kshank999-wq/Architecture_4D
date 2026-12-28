using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Architecture4D.App.Views;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using Architecture4D.Core.Video;

namespace Architecture4D.App;

/// <summary>
/// Videos made from the 3D view: frames rendered off screen at the video's size, a caption laid over them, and
/// written as a Motion-JPEG AVI. A walkthrough follows its camera keys; a build sequence shows the work step by
/// step - walls as bare frame until they are closed in - while the camera circles the building.
/// </summary>
public static class VideoMaker
{
    public static int Write(string path, Document doc, IList<(Vec3 eye, Vec3 target)> cameras, int width, int height, int fps,
                            Func<int, (Func<Element, bool>? filter, string caption, Document doc)>? perFrame, Action<int, int>? progress)
    {
        var view = new ModelView { ShowToolbar = false };
        Document? shown = null;
        Func<Element, bool>? lastFilter = null;
        using var fs = File.Create(path);
        using var avi = new AviWriter(fs, width, height, fps);
        for (int i = 0; i < cameras.Count; i++)
        {
            string caption = "";
            var d = doc;
            if (perFrame != null)
            {
                var (filter, cap, fd) = perFrame(i);
                caption = cap; d = fd;
                if (!ReferenceEquals(filter, lastFilter) || !ReferenceEquals(d, shown)) { view.Filter = filter; view.Show(d); shown = d; lastFilter = filter; }
            }
            else if (shown == null) { view.Show(d); shown = d; }
            view.SetCamera(cameras[i].eye, cameras[i].target);
            var frame = view.Snapshot(width, height);
            avi.AddFrame(Jpeg(Caption(frame, caption, width, height)));
            progress?.Invoke(i + 1, cameras.Count);
            if (i % 5 == 0) System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        }
        return avi.Frames;
    }

    private static BitmapSource Caption(BitmapSource frame, string caption, int w, int h)
    {
        if (string.IsNullOrEmpty(caption)) return frame;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(frame, new Rect(0, 0, w, h));
            var ft = new FormattedText(caption, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), h / 26.0, Brushes.White, 1);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), null, new Rect(0, h - ft.Height - h / 18.0, w, ft.Height + h / 18.0));
            dc.DrawText(ft, new Point(h / 30.0, h - ft.Height - h / 36.0));
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        return bmp;
    }

    private static byte[] Jpeg(BitmapSource bmp)
    {
        var enc = new JpegBitmapEncoder { QualityLevel = 88 };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// A build-sequence video: each step held for a few seconds as the camera circles once round the building.
    /// The project is copied, so showing walls as bare frame changes nothing of yours.
    /// </summary>
    public static int BuildVideo(string path, Document doc, List<BuildStep> steps, int width, int height, int fps, double secondsPerStep, Action<int, int>? progress)
    {
        var copy = new Document(Project.FromJson(doc.Project.ToJson()));
        var framed = new Document(Project.FromJson(doc.Project.ToJson()));
        framed.Edit("frame only", p => { foreach (var w in p.Elements.OfType<Wall>()) { w.ShowFraming = true; w.HiddenLayers = Enumerable.Range(0, p.Assembly(w.Assembly)?.Layers.Count ?? 0).ToList(); } });
        var b = Box3.Empty;
        foreach (var (_, g) in copy.All()) { var gb = g.Bounds(); if (!gb.IsEmpty) b = b.Union(gb); }
        int per = Math.Max(1, (int)Math.Round(secondsPerStep * fps));
        var cams = BuildSequence.Orbit(b, per * steps.Count, 1);
        var filters = steps.Select(s => (Func<Element, bool>)(e => s.Visible.Contains(e.Id))).ToList();
        return Write(path, copy, cams, width, height, fps, i =>
        {
            int k = Math.Min(steps.Count - 1, i / per);
            return (filters[k], $"{k + 1} / {steps.Count}   {steps[k].Caption}", steps[k].FramingOnly ? framed : copy);
        }, progress);
    }
}
