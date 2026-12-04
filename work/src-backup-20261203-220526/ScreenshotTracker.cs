using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace OpenRaid
{
    sealed class ScreenshotTracker : IDisposable
    {
        static readonly Regex NamePattern = new Regex(
            @"^\d{4}-\d{2}-\d{2}(?:\[\d{2}-\d{2}(?:-\d{2})?\]|_\d{2}-\d{2}-\d{2})_\s*(?<x>-?\d+(?:\.\d+)?)\s*,\s*(?<y>-?\d+(?:\.\d+)?)\s*,\s*(?<z>-?\d+(?:\.\d+)?)_",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        readonly Control _owner;
        static readonly Regex RotationPattern = new Regex(
            @"_\s*(?<qx>-?\d+(?:\.\d+)?)\s*,\s*(?<qy>-?\d+(?:\.\d+)?)\s*,\s*(?<qz>-?\d+(?:\.\d+)?)\s*,\s*(?<qw>-?\d+(?:\.\d+)?)_",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        readonly Action<PointF, PointF?, string> _onPosition;
        FileSystemWatcher _watcher;
        string _lastFile = "";
        DateTime _lastEvent = DateTime.MinValue;

        public ScreenshotTracker(Control owner, Action<PointF, PointF?, string> onPosition) { _owner = owner; _onPosition = onPosition; }
        public static string DefaultFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escape from Tarkov", "Screenshots");
        }
        public static bool TryParse(string filename, out PointF point)
        {
            point = PointF.Empty;
            string ext = Path.GetExtension(filename);
            if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)) return false;
            Match match = NamePattern.Match(Path.GetFileName(filename));
            float x, y, z;
            if (!match.Success || !float.TryParse(match.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                !float.TryParse(match.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                !float.TryParse(match.Groups["z"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out z) ||
                float.IsInfinity(x) || float.IsNaN(x) || float.IsInfinity(y) || float.IsNaN(y) || float.IsInfinity(z) || float.IsNaN(z)) return false;
            point = new PointF(x, z);
            return true;
        }
        public static PointF? TryParseDirection(string filename)
        {
            PointF point;
            if (!TryParse(filename, out point)) return null;
            string name = Path.GetFileName(filename);
            Match first = NamePattern.Match(name);
            Match rotation = RotationPattern.Match(name, first.Length - 1);
            if (!rotation.Success || rotation.Index != first.Length - 1) return null;
            double x, y, z, w;
            if (!double.TryParse(rotation.Groups["qx"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                !double.TryParse(rotation.Groups["qy"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                !double.TryParse(rotation.Groups["qz"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out z) ||
                !double.TryParse(rotation.Groups["qw"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out w)) return null;
            double magnitude = Math.Sqrt(x*x + y*y + z*z + w*w);
            if (double.IsNaN(magnitude) || double.IsInfinity(magnitude) || magnitude < 0.9 || magnitude > 1.1) return null;
            x /= magnitude; y /= magnitude; z /= magnitude; w /= magnitude;
            double dx = 2 * (x*z + w*y);
            double dz = 1 - 2 * (x*x + y*y);
            double horizontal = Math.Sqrt(dx*dx + dz*dz);
            if (horizontal < 0.05) return null;
            return new PointF((float)(dx / horizontal), (float)(dz / horizontal));
        }
        public void Start(string folder)
        {
            Stop();
            _watcher = new FileSystemWatcher(folder);
            _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime;
            _watcher.IncludeSubdirectories = false;
            _watcher.Created += OnFile;
            _watcher.Renamed += OnRename;
            _watcher.EnableRaisingEvents = true;
        }
        void OnRename(object sender, RenamedEventArgs e) { Handle(e.FullPath); }
        void OnFile(object sender, FileSystemEventArgs e) { Handle(e.FullPath); }
        void Handle(string path)
        {
            PointF point;
            if (!TryParse(path, out point) || _owner.IsDisposed || !_owner.IsHandleCreated) return;
            PointF? direction = TryParseDirection(path);
            try
            {
                _owner.BeginInvoke((MethodInvoker)delegate {
                    if (_owner.IsDisposed || _watcher == null) return;
                    if (string.Equals(_lastFile, path, StringComparison.OrdinalIgnoreCase) && (DateTime.UtcNow - _lastEvent).TotalSeconds < 2) return;
                    _lastFile = path; _lastEvent = DateTime.UtcNow;
                    _onPosition(point, direction, Path.GetFileName(path));
                });
            }
            catch (InvalidOperationException) { }
        }
        public void Stop()
        {
            FileSystemWatcher watcher = _watcher; _watcher = null;
            if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); }
        }
        public void Dispose() { Stop(); }
    }
}
