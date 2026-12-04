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
        static readonly Regex RotationPattern = new Regex(
            @"_\s*(?<qx>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)\s*,\s*(?<qy>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)\s*,\s*(?<qz>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)\s*,\s*(?<qw>-?\d+(?:\.\d+)?(?:e[+-]?\d+)?)_",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        readonly Control _owner;
        readonly Action<PointF, float, PointF?, string> _onPosition3D;
        FileSystemWatcher _watcher;
        string _lastFile = "";
        DateTime _lastEvent = DateTime.MinValue;

        public ScreenshotTracker(Control owner, Action<PointF, PointF?, string> onPosition)
            : this(owner, delegate(PointF pt, float y, PointF? dir, string fn) { if (onPosition != null) onPosition(pt, dir, fn); })
        {
        }

        public ScreenshotTracker(Control owner, Action<PointF, float, PointF?, string> onPosition3D)
        {
            _owner = owner;
            _onPosition3D = onPosition3D;
        }

        public static string DefaultFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escape from Tarkov", "Screenshots");
        }

        public static bool TryParse(string filename, out PointF point)
        {
            float y;
            return TryParse3D(filename, out point, out y);
        }

        public static bool TryParse3D(string filename, out PointF point, out float elevationY)
        {
            point = PointF.Empty;
            elevationY = 0f;
            if (string.IsNullOrEmpty(filename)) return false;
            string ext = Path.GetExtension(filename);
            if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)) return false;
            Match match = NamePattern.Match(Path.GetFileName(filename));
            float x, y, z;
            if (!match.Success ||
                !float.TryParse(match.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                !float.TryParse(match.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                !float.TryParse(match.Groups["z"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out z) ||
                float.IsInfinity(x) || float.IsNaN(x) ||
                float.IsInfinity(y) || float.IsNaN(y) ||
                float.IsInfinity(z) || float.IsNaN(z)) return false;
            point = new PointF(x, z);
            elevationY = y;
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
            double magnitude = Math.Sqrt(x * x + y * y + z * z + w * w);
            if (double.IsNaN(magnitude) || double.IsInfinity(magnitude) || magnitude < 0.9 || magnitude > 1.1) return null;
            x /= magnitude; y /= magnitude; z /= magnitude; w /= magnitude;
            double dx = 2 * (x * z + w * y);
            double dz = 1 - 2 * (x * x + y * y);
            double horizontal = Math.Sqrt(dx * dx + dz * dz);
            if (horizontal < 0.05) return null;
            return new PointF((float)(dx / horizontal), (float)(dz / horizontal));
        }

        public static string FindLatestScreenshot(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            try
            {
                string[] files = Directory.GetFiles(folder);
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                for (int i = 0; i < files.Length; i++)
                {
                    PointF pt;
                    if (!TryParse(files[i], out pt)) continue;
                    DateTime t = File.GetLastWriteTimeUtc(files[i]);
                    if (t > bestTime) { bestTime = t; best = files[i]; }
                }
                return best;
            }
            catch { return null; }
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
            float y;
            if (!TryParse3D(path, out point, out y) || _owner == null || _owner.IsDisposed || !_owner.IsHandleCreated) return;
            PointF? direction = TryParseDirection(path);
            try
            {
                _owner.BeginInvoke((MethodInvoker)delegate
                {
                    if (_owner.IsDisposed || _watcher == null) return;
                    if (string.Equals(_lastFile, path, StringComparison.OrdinalIgnoreCase) && (DateTime.UtcNow - _lastEvent).TotalSeconds < 2) return;
                    _lastFile = path;
                    _lastEvent = DateTime.UtcNow;
                    if (_onPosition3D != null) _onPosition3D(point, y, direction, Path.GetFileName(path));
                });
            }
            catch (InvalidOperationException) { }
        }

        public void Stop()
        {
            FileSystemWatcher watcher = _watcher;
            _watcher = null;
            if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); }
        }

        public void Dispose() { Stop(); }
    }
}
