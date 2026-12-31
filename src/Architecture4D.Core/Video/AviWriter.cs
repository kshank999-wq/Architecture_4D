using System.Text;

namespace Architecture4D.Core.Video;

/// <summary>
/// Writes a Motion-JPEG AVI: every frame a JPEG, no codec to install, and it plays in the Windows media players
/// and every video editor. Frames are written as they come; the headers and index are finished on Dispose.
/// </summary>
public sealed class AviWriter : IDisposable
{
    private readonly Stream _s;
    private readonly BinaryWriter _w;
    private readonly int _width, _height, _fps;
    private readonly List<(long offset, int size)> _index = new();
    private long _riffSizeAt, _moviStart, _framesAt, _lengthAt, _maxBytesAt, _bufferAt;
    private int _maxFrame;
    private bool _done;

    public int Frames => _index.Count;

    public AviWriter(Stream output, int width, int height, int fps)
    {
        _s = output; _w = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
        _width = width; _height = height; _fps = Math.Max(1, fps);
        WriteHeaders();
    }

    private void Fourcc(string s) => _w.Write(Encoding.ASCII.GetBytes(s));

    private void WriteHeaders()
    {
        Fourcc("RIFF"); _riffSizeAt = _s.Position; _w.Write(0); Fourcc("AVI ");
        Fourcc("LIST"); _w.Write(4 + 8 + 56 + 8 + 4 + 8 + 56 + 8 + 40); Fourcc("hdrl");
        // main header
        Fourcc("avih"); _w.Write(56);
        _w.Write(1_000_000 / _fps);           // microseconds per frame
        _maxBytesAt = _s.Position; _w.Write(0); // max bytes per second
        _w.Write(0);                          // padding granularity
        _w.Write(0x10);                       // AVIF_HASINDEX
        _framesAt = _s.Position; _w.Write(0);  // total frames
        _w.Write(0);                          // initial frames
        _w.Write(1);                          // streams
        _bufferAt = _s.Position; _w.Write(0);  // suggested buffer size
        _w.Write(_width); _w.Write(_height);
        _w.Write(0); _w.Write(0); _w.Write(0); _w.Write(0);
        // stream list
        Fourcc("LIST"); _w.Write(4 + 8 + 56 + 8 + 40); Fourcc("strl");
        Fourcc("strh"); _w.Write(56);
        Fourcc("vids"); Fourcc("MJPG");
        _w.Write(0); _w.Write((short)0); _w.Write((short)0); _w.Write(0);
        _w.Write(1); _w.Write(_fps);           // scale, rate: fps frames a second
        _w.Write(0);                           // start
        _lengthAt = _s.Position; _w.Write(0);  // length in frames
        _w.Write(0); _w.Write(-1); _w.Write(0); // buffer, quality, sample size
        _w.Write((short)0); _w.Write((short)0); _w.Write((short)_width); _w.Write((short)_height);
        Fourcc("strf"); _w.Write(40);
        _w.Write(40); _w.Write(_width); _w.Write(_height); _w.Write((short)1); _w.Write((short)24);
        Fourcc("MJPG"); _w.Write(_width * _height * 3); _w.Write(0); _w.Write(0); _w.Write(0); _w.Write(0);
        Fourcc("LIST"); _moviStart = _s.Position; _w.Write(0); Fourcc("movi");
    }

    /// <summary>Adds a frame: the bytes of a JPEG image the size of the video.</summary>
    public void AddFrame(byte[] jpeg)
    {
        if (_done) throw new InvalidOperationException("the video is finished");
        long at = _s.Position;
        Fourcc("00dc"); _w.Write(jpeg.Length); _w.Write(jpeg);
        if ((jpeg.Length & 1) == 1) _w.Write((byte)0);
        _index.Add((at - (_moviStart + 4), jpeg.Length));
        _maxFrame = Math.Max(_maxFrame, jpeg.Length);
    }

    public void Dispose()
    {
        if (_done) return;
        _done = true;
        long moviEnd = _s.Position;
        Fourcc("idx1"); _w.Write(_index.Count * 16);
        foreach (var (offset, size) in _index) { Fourcc("00dc"); _w.Write(0x10); _w.Write((int)offset); _w.Write(size); }
        long end = _s.Position;
        void Patch(long pos, int value) { _s.Position = pos; _w.Write(value); }
        Patch(_riffSizeAt, (int)(end - 8));
        Patch(_moviStart, (int)(moviEnd - _moviStart - 4));
        Patch(_framesAt, _index.Count);
        Patch(_lengthAt, _index.Count);
        Patch(_bufferAt, _maxFrame + 8);
        Patch(_maxBytesAt, _maxFrame * _fps);
        _s.Position = end;
        _w.Flush();
        _w.Dispose();
    }
}
