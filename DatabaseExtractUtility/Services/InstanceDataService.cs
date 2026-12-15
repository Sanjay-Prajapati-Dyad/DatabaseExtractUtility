using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Xml.Serialization;

namespace DatabaseExtractUtility.Services
{
    /// <summary>
    /// Singleton service that loads and monitors InstanceDB.xml from an external location.
    /// Automatically reloads when the file changes.
    /// </summary>
    public sealed class InstanceDataService : IDisposable
    {
        private static readonly Lazy<InstanceDataService> _instance =
            new Lazy<InstanceDataService>(() => new InstanceDataService());

        private readonly object _lock = new object();
        private readonly string _filePath;
        private FileSystemWatcher _watcher;
        private Timer _reloadTimer;
        private Timer _pollTimer;
        private DateTime _loadedWriteUtc = DateTime.MinValue;
        private long _loadedLength = -1;
        private int _polling;

        // FileSystemWatcher is unreliable on network shares (missed or dropped notifications),
        // so the file's timestamp/size is also checked on a timer as a safety net.
        private const int PollIntervalMs = 15000;
        private List<Instance> _instances;
        private DateTime _lastLoadTime;
        private bool _isDisposed;

        /// <summary>
        /// Event raised when instance data is successfully reloaded
        /// </summary>
        public event EventHandler<InstancesLoadedEventArgs> InstancesReloaded;

        /// <summary>
        /// Event raised when an error occurs loading the file
        /// </summary>
        public event EventHandler<InstancesLoadErrorEventArgs> LoadError;

        private InstanceDataService()
        {
            // Read file path from App.config
            _filePath = ConfigurationManager.AppSettings["InstanceDbPath"];

            if (string.IsNullOrWhiteSpace(_filePath))
            {
                // Fallback to legacy location if not configured
                _filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "InstanceDB.xml");
            }

            // Expand environment variables if present (e.g., %USERPROFILE%)
            _filePath = Environment.ExpandEnvironmentVariables(_filePath);

            _instances = new List<Instance>();

            // Initial load
            LoadInstances();

            // Setup file monitoring
            InitializeFileWatcher();
            _pollTimer = new Timer(_ => PollForChanges(), null, PollIntervalMs, PollIntervalMs);
        }

        private void PollForChanges()
        {
            if (_isDisposed) return;
            if (Interlocked.Exchange(ref _polling, 1) == 1) return; // previous poll still running
            try
            {
                var fi = new FileInfo(_filePath);
                if (!fi.Exists) return;
                if (fi.LastWriteTimeUtc != _loadedWriteUtc || fi.Length != _loadedLength)
                    LoadInstances();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[InstanceDataService] Poll failed: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        public static InstanceDataService Instance => _instance.Value;

        /// <summary>
        /// Copies the live InstanceDB file into a "Backup" subfolder next to it as
        /// InstanceDB_yyyyMMdd_HHmmss.xml. Call this right before overwriting the file.
        /// Throws if the backup cannot be created so the caller can abort the save.
        /// </summary>
        public static string BackupInstanceDb(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            string backupDir = Path.Combine(dir, "Backup");
            Directory.CreateDirectory(backupDir);

            string name = Path.GetFileNameWithoutExtension(filePath);
            string ext = Path.GetExtension(filePath);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string backupPath = Path.Combine(backupDir, name + "_" + stamp + ext);

            // Two saves within the same second: keep both instead of overwriting
            int n = 1;
            while (File.Exists(backupPath))
                backupPath = Path.Combine(backupDir, name + "_" + stamp + "_" + (n++) + ext);

            File.Copy(filePath, backupPath, false);
            return backupPath;
        }

        /// <summary>True when an Instance XML element is soft-deleted (is_delete = 1 / true).</summary>
        public static bool IsDeleted(System.Xml.Linq.XElement el)
        {
            string v = ((string)el?.Element("is_delete") ?? "").Trim();
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Soft-deletes the instance with the given Id: sets is_delete = 1 in InstanceDB.xml
        /// (the element is never removed). A timestamped backup is taken first.
        /// Returns false when no instance with that Id exists.
        /// </summary>
        public bool SoftDeleteInstance(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;

            System.Xml.Linq.XDocument doc;
            using (var fs = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                doc = System.Xml.Linq.XDocument.Load(fs);

            var el = doc.Root.Elements("Instance").FirstOrDefault(x => (string)x.Element("Id") == id);
            if (el == null) return false;

            var flag = el.Element("is_delete");
            if (flag != null) flag.Value = "1";
            else el.Add(new System.Xml.Linq.XElement("is_delete", "1"));

            BackupInstanceDb(_filePath);
            doc.Save(_filePath);
            ReloadInstances();
            return true;
        }

        /// <summary>
        /// Gets the current file path being monitored
        /// </summary>
        public string FilePath => _filePath;

        /// <summary>
        /// Gets a thread-safe copy of all instances
        /// </summary>
        public List<Instance> GetInstances()
        {
            lock (_lock)
            {
                return _instances.Where(i => !i.is_delete).ToList();
            }
        }

        /// <summary>
        /// Forces an immediate reload of the instance data
        /// </summary>
        public void ReloadInstances()
        {
            LoadInstances();
        }

        private void InitializeFileWatcher()
        {
            try
            {
                string directory = Path.GetDirectoryName(_filePath);
                string fileName = Path.GetFileName(_filePath);

                if (!Directory.Exists(directory))
                {
                    OnLoadError(new Exception($"Directory does not exist: {directory}"));
                    return;
                }

                _watcher = new FileSystemWatcher(directory, fileName)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    EnableRaisingEvents = true
                };

                _watcher.Changed += OnFileChanged;
                _watcher.Created += OnFileChanged;
                _watcher.Renamed += OnFileRenamed;
                _watcher.Error += OnWatcherError;
            }
            catch (Exception ex)
            {
                OnLoadError(ex);
            }
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            // Use a timer to debounce multiple file change events
            // (editors often trigger multiple events for a single save)
            lock (_lock)
            {
                _reloadTimer?.Dispose();
                _reloadTimer = new Timer(state => LoadInstances(), null, 500, Timeout.Infinite);
            }
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            if (e.Name.Equals(Path.GetFileName(_filePath), StringComparison.OrdinalIgnoreCase))
            {
                OnFileChanged(sender, e);
            }
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            OnLoadError(e.GetException());

            // Try to restart the watcher
            try
            {
                _watcher?.Dispose();
                InitializeFileWatcher();
            }
            catch (Exception ex)
            {
                OnLoadError(ex);
            }
        }

        private void LoadInstances()
        {
            if (_isDisposed) return;

            try
            {
                if (!File.Exists(_filePath))
                {
                    OnLoadError(new FileNotFoundException($"InstanceDB.xml not found at: {_filePath}"));
                    return;
                }

                // Remember what we are about to read, so a later write is never mistaken for this one
                var stamp = new FileInfo(_filePath);
                DateTime stampWriteUtc = stamp.LastWriteTimeUtc;
                long stampLength = stamp.Length;

                List<Instance> newInstances = null;
                int retryCount = 0;
                const int maxRetries = 3;

                // Retry logic for file locking issues
                while (retryCount < maxRetries)
                {
                    try
                    {
                        using (FileStream fs = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            XmlSerializer serializer = new XmlSerializer(typeof(ArrayOfInstance));
                            var result = (ArrayOfInstance)serializer.Deserialize(fs);
                            newInstances = result?.Instance ?? new List<Instance>();
                        }
                        break; // Success
                    }
                    catch (IOException) when (retryCount < maxRetries - 1)
                    {
                        // File might be locked, wait and retry
                        retryCount++;
                        Thread.Sleep(200);
                    }
                }

                if (newInstances != null)
                {
                    lock (_lock)
                    {
                        _instances = newInstances;
                        _lastLoadTime = DateTime.Now;
                        _loadedWriteUtc = stampWriteUtc;
                        _loadedLength = stampLength;
                    }

                    OnInstancesReloaded(newInstances.Count);
                }
            }
            catch (Exception ex)
            {
                OnLoadError(ex);
            }
        }

        private void OnInstancesReloaded(int count)
        {
            var handler = InstancesReloaded;
            if (handler == null) return;

            var args = new InstancesLoadedEventArgs(count, _lastLoadTime);
            var dispatcher = Application.Current?.Dispatcher;

            if (dispatcher == null || dispatcher.CheckAccess())
            {
                // Already on UI thread — fire synchronously so callers see updated state immediately
                handler.Invoke(this, args);
            }
            else
            {
                // Background thread (e.g. FileSystemWatcher timer) — marshal synchronously to UI thread
                dispatcher.Invoke(() => handler.Invoke(this, args));
            }
        }

        private void OnLoadError(Exception ex)
        {
            var handler = LoadError;
            if (handler == null) return;

            var args = new InstancesLoadErrorEventArgs(ex, _filePath);
            var dispatcher = Application.Current?.Dispatcher;

            if (dispatcher == null || dispatcher.CheckAccess())
            {
                handler.Invoke(this, args);
            }
            else
            {
                dispatcher.Invoke(() => handler.Invoke(this, args));
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;

            _isDisposed = true;
            _watcher?.Dispose();
            _reloadTimer?.Dispose();
            _pollTimer?.Dispose();
        }
    }

    /// <summary>
    /// Event args for successful instance load
    /// </summary>
    public class InstancesLoadedEventArgs : EventArgs
    {
        public int Count { get; }
        public DateTime LoadTime { get; }

        public InstancesLoadedEventArgs(int count, DateTime loadTime)
        {
            Count = count;
            LoadTime = loadTime;
        }
    }

    /// <summary>
    /// Event args for load errors
    /// </summary>
    public class InstancesLoadErrorEventArgs : EventArgs
    {
        public Exception Exception { get; }
        public string FilePath { get; }

        public InstancesLoadErrorEventArgs(Exception exception, string filePath)
        {
            Exception = exception;
            FilePath = filePath;
        }
    }

    /// <summary>
    /// Root XML element wrapper for deserialization
    /// </summary>
    [XmlRoot("ArrayOfInstance")]
    public class ArrayOfInstance
    {
        [XmlElement("Instance")]
        public List<Instance> Instance { get; set; }
    }
}
