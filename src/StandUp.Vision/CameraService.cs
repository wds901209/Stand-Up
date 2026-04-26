using Emgu.CV;

namespace StandUp.Vision;

public class CameraService : IDisposable
{
    private VideoCapture? _capture;
    private int _deviceIndex;
    private bool _disposed;

    public bool IsOpen => _capture != null && _capture.IsOpened;

    public bool TryOpen(int deviceIndex = 0)
    {
        _deviceIndex = deviceIndex;
        try
        {
            _capture?.Dispose();
            _capture = new VideoCapture(deviceIndex);
            if (!_capture.IsOpened)
            {
                _capture.Dispose();
                _capture = null;
                return false;
            }
            _capture.Set(Emgu.CV.CvEnum.CapProp.FrameWidth, 640);
            _capture.Set(Emgu.CV.CvEnum.CapProp.FrameHeight, 480);
            return true;
        }
        catch
        {
            _capture?.Dispose();
            _capture = null;
            return false;
        }
    }

    public Mat? GrabFrame()
    {
        if (_capture == null || !_capture.IsOpened) return null;
        var frame = new Mat();
        _capture.Read(frame);
        return frame.IsEmpty ? null : frame;
    }

    public void Close()
    {
        _capture?.Dispose();
        _capture = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _capture?.Dispose();
    }
}
