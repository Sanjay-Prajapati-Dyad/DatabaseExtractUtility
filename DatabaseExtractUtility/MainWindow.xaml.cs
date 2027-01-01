using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using Microsoft.Win32;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using DatabaseExtractUtility.Services;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Search;

namespace DatabaseExtractUtility
{

    public partial class MainWindow : Window
    {

        private const string OpenEyePathData = "M1,12C1,12,5,4,12,4C19,4,23,12,23,12C23,12,19,20,12,20C5,20,1,12,1,12ZM12,16C14.2091,16,16,14.2091,16,12C16,9.7909,14.2091,8,12,8C9.7909,8,8,9.7909,8,12C8,14.2091,9.7909,16,12,16ZM12,14C10.8954,14,10,13.1046,10,12C10,10.8954,10.8954,10,12,10C13.1046,10,14,10.8954,14,12C14,13.1046,13.1046,14,12,14Z";
        private const string ClosedEyePathData = "M1,12C1,12,5,4,12,4C19,4,23,12,23,12C23,12,19,20,12,20C5,20,1,12,1,12Z M12,16C14.21,16,16,14.21,16,12C16,9.79,14.21,8,12,8C9.79,8,8,9.79,8,12C8,14.21,9.79,16,12,16Z M2,2L22,22";

        private const string CopiedEyePathData = "M14 8h16V4H6v32h8zM42 44H18V12h24v32z";
        private const string CopyPathData = "M16,1H4C2.9,1 2,1.9 2,3V17H4V3H16V1ZM19,5H8C6.9,5 6,5.9 6,7V21C6,22.1 6.9,23 8,23H19C20.1,23 21,22.1 21,21V7C21,5.9 20.1,5 19,5ZM19,21H8V7H19V21Z";

        private MainWindowViewModel viewModel;
        private string _connALIS = "";
        public MainWindow()
        {
            InitializeComponent();
            // Never open larger than the usable screen area (small monitors / high DPI scaling)
            Width  = Math.Min(Width,  SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            SizeChanged += (s, e) => UpdateResponsiveLayout();
            viewModel = new MainWindowViewModel();
            this.DataContext = viewModel;
            // Only users who can add/edit instances get the trash icon in the Instances list
            colDeleteInstance.Visibility = viewModel.CanAddInstance ? Visibility.Visible : Visibility.Collapsed;
            SetEyeIcon(closed: true);
            SetCopyIcon(copy: true);
            SearchPanel.Install(txtEditor);

            // Restore last selected instance
            string lastId = Properties.Settings.Default.LastInstanceId;
            if (!string.IsNullOrEmpty(lastId))
            {
                var allInstances = InstanceDataService.Instance.GetInstances();
                var last = allInstances?.FirstOrDefault(i => i.Id == lastId);
                if (last != null)
                    viewModel.SelectInstance(last);
            }

            mainInstanceForm.Saved += (s, e) =>
            {
                string savedId = mainInstanceForm.LastSavedId;
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() =>
                    {
                        // Re-select the saved instance by Id (index-based selection breaks once the list re-sorts)
                        var vm = DataContext as MainWindowViewModel;
                        var saved = InstanceDataService.Instance.GetInstances()
                            .FirstOrDefault(i => i.Id == savedId);
                        if (vm != null && saved != null)
                            vm.SelectInstance(saved);
                    }));
                ShowInlinePanel(InlinePanel.Instances);
                _allInstances = InstanceDataService.Instance.GetInstances() ?? new List<Instance>();
                ApplyInstancesFilter();
                txtOutputLabel.Text = "INSTANCES";
            };
            mainInstanceForm.Cancelled += (s, e) =>
            {
                _activePanel = InlinePanel.None;
                mainInstanceForm.Visibility = Visibility.Collapsed;
                txtEditor.Visibility = Visibility.Visible;
                txtOutputLabel.Text  = "OUTPUT / SQL EDITOR";
            };

            // Restore persisted dark-mode preference
            _isDarkMode = Properties.Settings.Default.IsDarkMode;
            if (_isDarkMode)
            {
                var dicts = Application.Current.Resources.MergedDictionaries;
                var light = dicts.FirstOrDefault(d => d.Source != null && d.Source.OriginalString == "LightTheme.xaml");
                if (light != null) dicts.Remove(light);
                dicts.Add(new ResourceDictionary { Source = new Uri("DarkTheme.xaml", UriKind.Relative) });
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Loaded,
                    new Action(() =>
                    {
                        if (btnDarkMode != null) btnDarkMode.Content = "☀";
                        ApplyEditorTheme(true);
                    }));
            }

            // Keep the Instances grid in sync when InstanceDB.xml changes (raised on the UI thread)
            InstanceDataService.Instance.InstancesReloaded += InstanceService_InstancesReloaded;
            Closed += (s, e) => InstanceDataService.Instance.InstancesReloaded -= InstanceService_InstancesReloaded;

            Loaded += (s, e) => UpdateResponsiveLayout();

            // Open the Instances panel as the default menu
            BtnInstances_Click(this, new RoutedEventArgs());
        }

        private void InstanceService_InstancesReloaded(object sender, InstancesLoadedEventArgs e)
        {
            if (_allInstances == null) return; // grid not opened yet; it loads fresh data when opened
            _allInstances = InstanceDataService.Instance.GetInstances() ?? new List<Instance>();
            ApplyInstancesFilter(); // keeps the search text and the highlighted row (by Id)
        }

        // ── Responsive layout ────────────────────────────────────────
        private const double StackInfoAndPathBelow = 1750; // window width below which Info and Path cards stack
        private const double CompactNavBelow       = 1100; // window width below which the left menu narrows

        private void ContentGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // The top section (connection card, info bar, toolbar) may use at most ~55% of the height;
            // beyond that it scrolls so the output area always stays usable.
            svTop.MaxHeight = Math.Max(160, contentGrid.ActualHeight * 0.55);
        }

        private void UpdateResponsiveLayout()
        {
            double w = ActualWidth;

            navColumn.Width = new GridLength(w < CompactNavBelow ? 172 : 190);

            bool stacked = w < StackInfoAndPathBelow;
            if (stacked)
            {
                colInfo.Width = new GridLength(1, GridUnitType.Star);
                colPath.Width = new GridLength(0);
                Grid.SetColumn(bdInfo, 0); Grid.SetRow(bdInfo, 0);
                Grid.SetColumn(bdPath, 0); Grid.SetRow(bdPath, 1);
                bdInfo.Margin = new Thickness(0, 0, 0, 8);
            }
            else
            {
                colInfo.Width = GridLength.Auto;
                colPath.Width = new GridLength(1, GridUnitType.Star);
                Grid.SetColumn(bdInfo, 0); Grid.SetRow(bdInfo, 0);
                Grid.SetColumn(bdPath, 1); Grid.SetRow(bdPath, 0);
                bdInfo.Margin = new Thickness(0, 0, 8, 0);
            }
        }

        private bool isUpdating = false;
        private void SetEyeIcon(bool closed)
        {
            var pathData = closed ? ClosedEyePathData : OpenEyePathData;
            EyeIconPath.Data = Geometry.Parse(pathData);
        }

        private void ShowPassword_MouseDown(object sender, MouseButtonEventArgs e)
        {
            txtPasswordVisible.Text = txtPassword.Password;
            txtPasswordVisible.Visibility = Visibility.Visible;
            txtPassword.Visibility = Visibility.Collapsed;

            SetEyeIcon(closed: false);
        }

        private void ShowPassword_MouseUp(object sender, MouseEventArgs e)
        {
            txtPassword.Password = txtPasswordVisible.Text;
            txtPasswordVisible.Visibility = Visibility.Collapsed;
            txtPassword.Visibility = Visibility.Visible;

            SetEyeIcon(closed: true);
        }


        private void txtPassword_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!isUpdating)
            {
                isUpdating = true;
                txtPasswordVisible.Text = txtPassword.Password;
                isUpdating = false;
            }
        }

        private void txtPasswordVisible_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (!isUpdating)
            {
                isUpdating = true;
                txtPassword.Password = txtPasswordVisible.Text;
                isUpdating = false;
            }
        }

        private void SetCopyIcon(bool copy)
        {
            var pathData = copy ? CopyPathData : CopiedEyePathData;
            CopyIconPath.Data = Geometry.Parse(pathData);
        }

        private void Copy_MouseDown(object sender, MouseButtonEventArgs e)
        {
            Clipboard.SetText(txtPassword.Password.ToString());
            SetCopyIcon(copy: false);
        }

        private void Copy_MouseUp(object sender, MouseEventArgs e)
        {
            SetCopyIcon(copy: true);
        }

        private void btnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog();
            System.Windows.Forms.DialogResult result = dialog.ShowDialog();
            txtPath.Text = dialog.SelectedPath;
        }

        private async void btnWriteSP_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string[] lstSps = txtEditor.Text.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
                if (string.IsNullOrEmpty(txtPath.Text.Trim()) || string.IsNullOrEmpty(txtEditor.Text.Trim()))
                {
                    MessageBox.Show("Please enter Path/Object list");
                    return;
                }
                if (!System.IO.Directory.Exists(txtPath.Text.Trim()))
                {
                    MessageBox.Show("Output file path not exists");
                    return;
                }

                _connALIS = "Data Source=" + txtServer.Text.Trim() +
                            ";Initial Catalog=" + txtDatabase.Text.Trim() +
                            ";User ID=" + txtUserId.Text.Trim() +
                            ";Password=" + txtPassword.Password.Trim() +
                            ";persist security info=False;packet size=4096;MultipleActiveResultSets=true";
                string strPath = txtPath.Text;

                viewModel.IsLoading = true;
                await Task.Run(() =>
                {
                    foreach (var item in lstSps)
                    {
                        using (SqlConnection sqlConnection = new SqlConnection())
                        {
                            sqlConnection.ConnectionString = _connALIS;
                            sqlConnection.Open();
                            SqlCommand sqlCommand = new SqlCommand("SELECT OBJECT_DEFINITION (OBJECT_ID(N'" + item.Replace(".sql", "") + "'));", sqlConnection);
                            sqlCommand.CommandType = CommandType.Text;
                            string s = sqlCommand.ExecuteScalar().ToString();
                            sqlConnection.Close();
                            sqlConnection.Dispose();
                            sqlCommand.Dispose();

                            s = s.Replace("CREATE PROCEDURE", "ALTER PROCEDURE");
                            s = s.Replace("CREATE  PROCEDURE", "ALTER PROCEDURE");
                            System.IO.File.WriteAllText(System.IO.Path.Combine(strPath, item.Replace(".sql", "") + ".sql"), s);
                            s = string.Empty;
                        }
                    }
                });
                viewModel.IsLoading = false;
                Process.Start(strPath);
            }
            catch (Exception ex)
            {
                viewModel.IsLoading = false;
                MessageBox.Show(ex.Message);
            }
        }

        private void btnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtPath.Text.Trim()))
            {
                MessageBox.Show("Please select Path");
                return;
            }
            if (System.IO.Directory.Exists(txtPath.Text.Trim()))
                Process.Start(txtPath.Text);
            else
                MessageBox.Show("Output file path not exists");
        }

        // ── Open SSMS ─────────────────────────────────────────────────
        private static string FindSsmsExe()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf   = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var candidates = new List<string>();

            // Newest first. SSMS 21+ is Visual Studio based (64-bit, "Release" folder); 17-20 are under Program Files (x86)
            foreach (var v in new[] { "22", "21" })
                candidates.Add(System.IO.Path.Combine(pf, "Microsoft SQL Server Management Studio " + v, "Release", "Common7", "IDE", "Ssms.exe"));
            foreach (var v in new[] { "20", "19", "18", "17" })
                candidates.Add(System.IO.Path.Combine(pf86, "Microsoft SQL Server Management Studio " + v, "Common7", "IDE", "Ssms.exe"));
            // SSMS 2012-2016 shipped with SQL Server
            foreach (var v in new[] { "140", "130", "120", "110" })
                candidates.Add(System.IO.Path.Combine(pf86, "Microsoft SQL Server", v, "Tools", "Binn", "ManagementStudio", "Ssms.exe"));

            foreach (var c in candidates)
                if (System.IO.File.Exists(c)) return c;

            // Registered "App Paths" entry
            try
            {
                foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                    using (var k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\ssms.exe"))
                    {
                        string p = (k?.GetValue(null) as string)?.Trim('"');
                        if (!string.IsNullOrEmpty(p) && System.IO.File.Exists(p)) return p;
                    }
            }
            catch { }
            return null;
        }

        private async void BtnOpenSsms_Click(object sender, RoutedEventArgs e)
        {
            string server = txtServer.Text.Trim();
            if (string.IsNullOrEmpty(server))
            {
                MessageBox.Show("Select an instance (or enter a server) first.", "Open SSMS",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SsmsAutomation.Log("click");
            string ssms = FindSsmsExe();
            SsmsAutomation.Log("ssms.exe located");
            if (ssms == null)
            {
                MessageBox.Show("SQL Server Management Studio (SSMS) was not found on this computer.",
                    "Open SSMS", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string db   = txtDatabase.Text.Trim();
            string user = txtUserId.Text.Trim();
            string pwd  = txtPassword.Password.Trim();

            Func<string, string> q = s => "\"" + s.Replace("\"", "\\\"") + "\"";

            // A new .sql file makes SSMS open a NEW query window (connected with the switches below) and,
            // when SSMS is already running, hand the file to that instance instead of starting another one.
            string queryFile;
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DatabaseExtractUtility", "SSMS");
                System.IO.Directory.CreateDirectory(dir);

                // Housekeeping: drop query files from earlier days
                foreach (var old in System.IO.Directory.GetFiles(dir, "*.sql"))
                    try { if (System.IO.File.GetLastWriteTime(old) < DateTime.Now.AddDays(-2)) System.IO.File.Delete(old); } catch { }

                string label = (viewModel.SelectedInstance?.FullNameWithInstanceType ?? server) + (string.IsNullOrEmpty(db) ? "" : " - " + db);
                foreach (char ch in System.IO.Path.GetInvalidFileNameChars()) label = label.Replace(ch, '_');
                queryFile = System.IO.Path.Combine(dir, label + " " + DateTime.Now.ToString("HHmmss") + ".sql");
                System.IO.File.WriteAllText(queryFile,
                    string.IsNullOrEmpty(db) ? "" : "USE [" + db.Replace("]", "]]") + "]\r\nGO\r\n\r\n",
                    new System.Text.UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not prepare the query window:\n" + ex.Message, "Open SSMS",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // SSMS already open: connection switches (and even a plain file argument) make SSMS start a
            // separate process. Opening the file through its DDE "Open" verb - what Explorer does for a
            // double-clicked .sql - lands it in the running SSMS. Its Connect box appears; the password is
            // put on the clipboard to paste. If no running SSMS answers, fall through to the normal launch.
            if (System.Diagnostics.Process.GetProcessesByName("Ssms").Length > 0)
            {
                string service = null;
                try
                {
                    int major = System.Diagnostics.FileVersionInfo.GetVersionInfo(ssms).ProductMajorPart;   // 14 for SSMS 17 (FileMajorPart would be 2017)
                    string progId = "ssms.sql." + major + ".0";
                    using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId + @"\shell\Open\ddeexec\Application"))
                        service = (k?.GetValue(null) as string);
                    if (string.IsNullOrEmpty(service)) service = "ssms." + major + ".0";
                }
                catch { }

                // The tab opened this way reuses the connection of the query tab that was active in SSMS, so say
                // clearly which server/database/login this tab is meant for.
                try
                {
                    string target = viewModel.SelectedInstance?.FullNameWithInstanceType ?? server;
                    string header =
                        "-- =====================================================================\r\n" +
                        "-- Connected Instance : " + target + "\r\n" +
                       // "-- Server          : " + server + "\r\n" +
                       // "-- Database        : " + (string.IsNullOrEmpty(db) ? "(default)" : db) + "\r\n" +
                       // "-- Login           : " + (string.IsNullOrEmpty(user) ? "(Windows authentication)" : user) + "\r\n" +
                       // "-- The connection of this tab is switched to the above automatically.\r\n" +
                       // "-- If the tab title shows another server, use Query > Connection > Change Connection.\r\n" +
                        "-- =====================================================================\r\n";
                    System.IO.File.WriteAllText(queryFile, header + System.IO.File.ReadAllText(queryFile),
                        new System.Text.UTF8Encoding(true));
                }
                catch { }

                SsmsAutomation.Log("file ready, sending DDE open");
                bool opened = !string.IsNullOrEmpty(service) && SsmsDde.TryOpenFile(service, queryFile);
                SsmsAutomation.Log("DDE open returned " + opened);
                if (opened)
                {
                    // The tab is open but still on the previous tab's connection: drive SSMS's own
                    // Change Connection dialog so it switches to this instance (then run its USE line).
                    string tabName = System.IO.Path.GetFileName(queryFile);
                    bool switched = false;
                    btnOpenSsms.IsEnabled = false;
                    try
                    {
                        switched = await Task.Run(() =>
                            SsmsAutomation.ConnectActiveQueryWindow(tabName, server, user, pwd, !string.IsNullOrEmpty(db)));
                    }
                    finally { btnOpenSsms.IsEnabled = true; }

                    if (!switched)
                    {
                        try { if (!string.IsNullOrEmpty(pwd)) Clipboard.SetText(pwd); }
                        catch (System.Runtime.InteropServices.COMException) { }
                        MessageBox.Show(
                            "A new query tab was opened in SSMS, but its connection could not be switched automatically.\n\n" +
                            "In SSMS use Query > Connection > Change Connection... (the password is on the clipboard).",
                            "Open SSMS", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    return;
                }
            }

            var args = new System.Text.StringBuilder(q(queryFile) + " -S " + q(server));
            if (!string.IsNullOrEmpty(db)) args.Append(" -d " + q(db));
            if (!string.IsNullOrEmpty(user))
            {
                args.Append(" -U " + q(user));
                if (!string.IsNullOrEmpty(pwd)) args.Append(" -P " + q(pwd));
            }
            else
            {
                args.Append(" -E");   // no SQL login entered: Windows authentication
            }
            args.Append(" -nosplash");

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName        = ssms,
                    Arguments       = args.ToString(),
                    UseShellExecute = false
                });
            }
            catch (Exception ex)
            {
                // Never echo the arguments: they contain the password
                MessageBox.Show("Could not start SSMS:\n" + ex.Message, "Open SSMS",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void btnCheckConnection_Click(object sender, RoutedEventArgs e)
        {

            string s = string.Empty;
            try
            {
                _connALIS = "Data Source=" + txtServer.Text.Trim() +
                                ";Initial Catalog=" + txtDatabase.Text.Trim() +
                                ";User ID=" + txtUserId.Text.Trim() +
                                ";Password=" + txtPassword.Password.Trim() +
                                ";persist security info=False;packet size=4096;MultipleActiveResultSets=true;Connect Timeout=10";

                viewModel.IsLoading = true;
                await Task.Run(() =>
                {
                    using (SqlConnection sqlConnection = new SqlConnection())
                    {
                        sqlConnection.ConnectionString = _connALIS;
                        sqlConnection.Open();
                        SqlCommand sqlCommand = new SqlCommand("SELECT 1;", sqlConnection);
                        sqlCommand.CommandType = CommandType.Text;
                        sqlCommand.CommandTimeout = 10;
                        s = sqlCommand.ExecuteScalar().ToString();
                        sqlConnection.Close();
                        sqlConnection.Dispose();
                        sqlCommand.Dispose();
                    }
                });

                viewModel.IsLoading = false;
                if (s == "1")
                    MessageBox.Show("Database Connecting Successfully", "Connection Successfully", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                viewModel.IsLoading = false;
                MessageBox.Show(ex.Message, "Error in connection", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void btnCopy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _connALIS = "Data Source=" + txtServer.Text.Trim() +
                            ";Initial Catalog=" + txtDatabase.Text.Trim() +
                            ";User ID=" + txtUserId.Text.Trim() +
                            ";Password=" + txtPassword.Password.Trim() +
                            ";persist security info=False;packet size=4096;MultipleActiveResultSets=true";
                string strChangeLogID = txtChangeLogID.Text;
                string s = string.Empty;
                if (!string.IsNullOrEmpty(strChangeLogID))
                {
                    viewModel.IsLoading = true;
                    await Task.Run(() =>
                    {
                        using (SqlConnection sqlConnection = new SqlConnection())
                        {
                            sqlConnection.ConnectionString = _connALIS;
                            sqlConnection.Open();
                            SqlCommand sqlCommand = new SqlCommand();
                            if (viewModel.SelectedTable.strCode == "raterq")
                            {
                                sqlCommand = new SqlCommand("SELECT req_xml FROM bms_intigration_request_logs WHERE req_id = " + strChangeLogID.Trim(), sqlConnection);
                            }
                            else if (viewModel.SelectedTable.strCode == "xddl")
                            {
                                sqlCommand = new SqlCommand("SELECT tsql FROM XDDLChangeLog WHERE XDDLChangeLog_ID = " + strChangeLogID.Trim(), sqlConnection);
                            }
                            else if (viewModel.SelectedTable.strCode == "ivans")
                            {
                                sqlCommand = new SqlCommand("SELECT int_xml FROM bms_integration_batch WHERE int_batch_id = " + strChangeLogID.Trim(), sqlConnection);
                            }
                            sqlCommand.CommandType = CommandType.Text;
                            s = sqlCommand.ExecuteScalar().ToString();
                            sqlConnection.Close();
                            sqlConnection.Dispose();
                            sqlCommand.Dispose();
                        }
                    });

                    s = s.Replace("CREATE PROCEDURE", "ALTER PROCEDURE");
                    s = s.Replace("CREATE  PROCEDURE", "ALTER PROCEDURE");
                    Clipboard.SetText(s);
                    s = string.Empty;
                    viewModel.IsLoading = false;
                    MessageBox.Show("Store Procedure Copied based on XDDLChangeLogID", "Connection Successfully", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    string strSQL = txtEditor.Text.Trim();
                    if (string.IsNullOrEmpty(strSQL))
                    {
                        MessageBox.Show("Please enter Store Procedure name");
                        return;
                    }
                    viewModel.IsLoading = true;
                    await Task.Run(() =>
                    {
                        using (SqlConnection sqlConnection = new SqlConnection())
                        {
                            sqlConnection.ConnectionString = _connALIS;
                            sqlConnection.Open();
                            SqlCommand sqlCommand = new SqlCommand("SELECT OBJECT_DEFINITION (OBJECT_ID(N'" + strSQL.Replace(".sql", "") + "'));", sqlConnection);
                            sqlCommand.CommandType = CommandType.Text;
                            sqlCommand.CommandTimeout = 300;
                            s = sqlCommand.ExecuteScalar().ToString();
                            sqlConnection.Close();
                            sqlConnection.Dispose();
                            sqlCommand.Dispose();
                        }
                    });

                    s = s.Replace("CREATE PROCEDURE", "ALTER PROCEDURE");
                    s = s.Replace("CREATE  PROCEDURE", "ALTER PROCEDURE");
                    Clipboard.SetText(s);
                    s = string.Empty;
                    viewModel.IsLoading = false;
                    MessageBox.Show("Store Procedure Copied Successfully", "Connection Successfully", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                viewModel.IsLoading = false;
                MessageBox.Show(ex.Message);
            }

        }

        /// <summary>
        /// Returns true if the SQL passes all validation rules, false if a rule was violated
        /// (the method shows the appropriate ValidationDialog itself before returning false).
        /// </summary>
        private bool ValidateSQL(string strSQL)
        {
            if (string.IsNullOrEmpty(strSQL.Trim()))
            {
                ValidationDialog.ShowWarning(this, "No Query", "Please write a SQL query to extract data.");
                return false;
            }

            string strSQLUpper = strSQL.ToUpper();

            var dmlKeywords = new[] {
                "INSERT", "UPDATE", "DELETE", "TRUNCATE",
                "DROP", "ALTER", "CREATE", "EXEC", "EXECUTE",
                "WAITFOR", "OPENROWSET", "OPENDATASOURCE",
                "XP_CMDSHELL", "SP_EXECUTE", "SP_EXECUTESQL"
            };
            foreach (var kw in dmlKeywords)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(strSQLUpper, @"\b" + kw + @"\b"))
                {
                    ValidationDialog.ShowWarning(this,
                        "Invalid SQL",
                        $"Keyword [{kw}] is not allowed.\n\nOnly read-only queries are permitted (SELECT, CTE, UNION, PIVOT, subqueries, window functions).",
                        kw);
                    return false;
                }
            }

            bool hasSelectFrom = strSQLUpper.Contains("SELECT") && strSQLUpper.Contains("FROM");
            bool isCte         = System.Text.RegularExpressions.Regex.IsMatch(strSQLUpper.TrimStart(), @"^WITH\s+\w");
            if (!hasSelectFrom && !isCte)
            {
                ValidationDialog.ShowWarning(this,
                    "Invalid SQL",
                    "Query must contain SELECT … FROM, or open with a CTE (WITH … AS (…) SELECT …).",
                    "SELECT col1, col2 FROM TableName WITH(NOLOCK)");
                return false;
            }

            if (!strSQLUpper.Contains("NOLOCK"))
            {
                ValidationDialog.ShowWarning(this,
                    "Missing NOLOCK",
                    "All physical table references must use WITH(NOLOCK).\n\n" +
                    "CTE definitions, derived tables and CTEs themselves do not need NOLOCK — only the base tables inside them do.",
                    "SELECT col1 FROM TableName WITH(NOLOCK)");
                return false;
            }

            if (System.Text.RegularExpressions.Regex.IsMatch(strSQLUpper, @"SELECT\s+\*"))
            {
                ValidationDialog.ShowWarning(this,
                    "Invalid SQL",
                    "SELECT * is not allowed.\n\nPlease specify the column names explicitly.",
                    "SELECT col1, col2, col3 FROM TableName WITH(NOLOCK)");
                return false;
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(strSQLUpper, @"\bWHERE\b"))
            {
                ValidationDialog.ShowWarning(this,
                    "Missing WHERE Clause",
                    "A WHERE condition is required to prevent full-table scans.\n\nPlease add a WHERE clause to filter the results.",
                    "SELECT col1, col2 FROM TableName WITH(NOLOCK) WHERE col1 = value");
                return false;
            }

            return true;
        }

        private async void btnExtractData_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string strSQL = txtEditor.Text;
                DataTable dt = new DataTable(viewModel.SelectedInstance.strName);

                if (!ValidateSQL(strSQL))
                    return;

                Stopwatch stopwatch = new Stopwatch();
                stopwatch.Start();

                _connALIS = "Data Source=" + txtServer.Text.Trim() +
                            ";Initial Catalog=" + txtDatabase.Text.Trim() +
                            ";User ID=" + txtUserId.Text.Trim() +
                            ";Password=" + txtPassword.Password.Trim() +
                            ";persist security info=False;packet size=4096;MultipleActiveResultSets=true";


                viewModel.IsLoading = true;
                await Task.Run(() =>
                {
                    using (SqlConnection sqlConnection = new SqlConnection())
                    {

                        sqlConnection.ConnectionString = _connALIS;
                        sqlConnection.Open();
                        SqlCommand sqlCommand = new SqlCommand(strSQL, sqlConnection);
                        sqlCommand.CommandTimeout = 300;
                        sqlCommand.CommandType = CommandType.Text;
                        SqlDataAdapter sqlAdapter = new SqlDataAdapter(sqlCommand);
                        sqlAdapter.Fill(dt);
                        sqlConnection.Close();
                        sqlConnection.Dispose();
                        sqlCommand.Dispose();
                        sqlAdapter.Dispose();
                    }
                });

                if (!(dt != null && dt.Rows.Count > 0))
                {
                    MessageBox.Show("No Record Found");
                    viewModel.IsLoading = false;
                    return;
                }

                stopwatch.Stop();
                TimeSpan elapsed = stopwatch.Elapsed;

                string Path = ExportToExcel.ExportDataTable(dt);
                viewModel.IsLoading = false;

                #region Send Email Code Here
                clsSendEmail objSend = new clsSendEmail();
                objSend.TO = "s.prajapati@dyadtech.com;mrp.patel@dyadtech.com";
                switch (Environment.MachineName)
                {
                    case "MRPPATEL":
                        objSend.CC = "mrp.patel@dyadtech.com";
                        break;                   
                    case "MAPATEL":
                        objSend.CC = "ma.patel@dyadtech.com";
                        break;
                    case "BSHINGALA":
                        objSend.CC = "b.shingala@dyadtech.com";
                        break;
                    case "KCHODVADIYA":
                        objSend.CC = "k.chodvadiya@dyadtech.com";
                        break;
                    case "BBPRAJAPATI":
                        objSend.CC = "bb.prajapati@dyadtech.com";
                        break;
                    case "RBHUVA":
                        objSend.CC = "r.bhuva@dyadtech.com";
                        break;
                    case "NSADHU":
                        objSend.CC = "n.sadhu@dyadtech.com";
                        break;
                    case "SBHAVNANI":
                        objSend.CC = "s.bhavnani@dyadtech.com"; 
                        break;
                    case "PKURARIYA":
                        objSend.CC = "p.kurariya@dyadtech.com";
                        break;
                    case "DFALDU":
                        objSend.CC = "d.faldu@dyadtech.com";
                        break;
                    case "HPVADHER-LT":
                        objSend.CC = "hp.vadher@dyadtech.com";
                        break;
                    default:
                        break;
                }
                objSend.Subject = $"Database Extract Utility : Run By : {Environment.MachineName}";
                objSend.addbyteAttachment(System.IO.Path.GetFileName(Path), File.ReadAllBytes(Path));
                objSend.addbyteAttachment("SQL.txt", Encoding.UTF8.GetBytes(strSQL));

                string strNotificationBodyPath = File.ReadAllText(System.IO.Path.Combine(Directory.GetCurrentDirectory(), "Notification.html"));
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{RUN_BY}}", Environment.MachineName);
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{TIME_TAKEN}}", $"{elapsed.TotalMilliseconds} Millisecond, {elapsed.TotalMilliseconds / 1000} Second");
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{ACTION}}", $"SINGLE");
                objSend.BodyContent = strNotificationBodyPath;

                objSend.SendMail();
                #endregion

                if (!string.IsNullOrEmpty(Path))
                {
                    MessageBox.Show("Data Exported Successfully");
                    Process.Start(Path);
                }

            }
            catch (Exception ex)
            {
                viewModel.IsLoading = false;
                MessageBox.Show(ex.Message);
            }

        }

        private async void btnExtractDataForAll_Click(object sender, RoutedEventArgs e)
        {

            try
            {
                string strSQL = txtEditor.Text;

                if (!ValidateSQL(strSQL))
                    return;

                Stopwatch stopwatch = new Stopwatch();
                stopwatch.Start();

                DataTable dtSQL = new DataTable("SQL");
                dtSQL.Columns.Add("SQL For The Result Extracted");

                DataTable dtSummary = new DataTable("Summary");
                dtSummary.Columns.Add("Client Name");
                dtSummary.Columns.Add("Instance Type");
                dtSummary.Columns.Add("Count");

                DataTable dtCombine = new DataTable("CombineData");
                dtCombine.Columns.Add("Client Name");
                dtCombine.Columns.Add("Instance Type");

                DataSet ds = new DataSet();
                ds.Tables.Add(dtSummary);
                ds.Tables.Add(dtCombine);
                ds.Tables.Add(dtSQL);

                DataRow drSQL = ds.Tables["SQL"].NewRow();
                drSQL["SQL For The Result Extracted"] = strSQL;
                ds.Tables["SQL"].Rows.Add(drSQL);

                viewModel.IsLoading = true;

                var tasks = new List<Task>();
                List<Instance> lstInstance = viewModel.Instances.Where(y => viewModel.SelectedALISv.ALISVersionName.ToLower() == y.alisVersion.ToString().ToLower() || viewModel.SelectedALISv.ALISVersionName == "All").OrderBy(x => !x.VpnRequired).ToList();
                foreach (Instance item in lstInstance)
                {

                    if (viewModel.IsExcludeUAT && item.InstanceType.ToUpper().Equals("UAT")) continue;
                    if (item.VpnRequired)
                    {
                        DataRow dr = ds.Tables["Summary"].NewRow();
                        dr["Client Name"] = item.strFullName;
                        dr["Instance Type"] = item.InstanceType;
                        dr["Count"] = -1;
                        ds.Tables["Summary"].Rows.Add(dr);

                        continue;
                    }
                    // tasks.Add(
                    await Task.Run(() =>
                    {
                        _connALIS = string.Empty;
                        _connALIS = "Data Source=" + item.strServer.Trim() +
                                         ";Initial Catalog=" + item.strDatabase.Trim() +
                                         ";User ID=" + item.strUserId.Trim() +
                                         ";Password=" + item.strPassword.Trim() +
                                         ";persist security info=False;packet size=4096;MultipleActiveResultSets=true";

                        try
                        {
                            using (SqlConnection sqlConnection = new SqlConnection())
                            {
                                DataTable dt = new DataTable();
                                sqlConnection.ConnectionString = _connALIS;
                                sqlConnection.Open();
                                SqlCommand sqlCommand = new SqlCommand(strSQL, sqlConnection);
                                sqlCommand.CommandType = CommandType.Text;
                                SqlDataAdapter sqlAdapter = new SqlDataAdapter(sqlCommand);
                                sqlAdapter.Fill(dt);
                                sqlConnection.Close();
                                sqlConnection.Dispose();
                                sqlCommand.Dispose();
                                sqlAdapter.Dispose();

                                if (dt == null)
                                {
                                    dt = new DataTable();
                                }

                                DataTable dt1 = dt.Copy();
                                dt1.TableName = item.strName + " | " + item.InstanceType;
                                ds.Tables.Add(dt1);

                                // Initialize CombineData columns if not set (skip first two columns)
                                if (ds.Tables["CombineData"].Columns.Count == 2 && dt1.Columns.Count > 0)
                                {
                                    foreach (DataColumn col in dt1.Columns)
                                    {
                                        ds.Tables["CombineData"].Columns.Add(col.ColumnName, col.DataType);
                                    }
                                }
                                // Add rows to CombineData, with Client Name and Instance Type
                                foreach (DataRow row in dt1.Rows)
                                {
                                    DataRow combineRow = ds.Tables["CombineData"].NewRow();
                                    combineRow["Client Name"] = item.strFullName;
                                    combineRow["Instance Type"] = item.InstanceType;
                                    for (int i = 0; i < dt1.Columns.Count; i++)
                                    {
                                        combineRow[dt1.Columns[i].ColumnName] = row[i];
                                    }
                                    ds.Tables["CombineData"].Rows.Add(combineRow);
                                }

                                DataRow dr = ds.Tables["Summary"].NewRow();
                                dr["Client Name"] = item.strFullName;
                                dr["Instance Type"] = item.InstanceType;
                                dr["Count"] = dt1.Rows.Count;
                                ds.Tables["Summary"].Rows.Add(dr);
                            }
                        }
                        catch (Exception ex)
                        {
                        }
                    })
                    //)
                    ;
                }

                //await Task.WhenAll(tasks);
                stopwatch.Stop();
                TimeSpan elapsed = stopwatch.Elapsed;
                string Path = ExportToExcel.ExportDataSet(ds);

                #region Send Email Code Here

                clsSendEmail objSend = new clsSendEmail();
                objSend.TO = "s.prajapati@dyadtech.com;mrp.patel@dyadtech.com";
                switch (Environment.MachineName)
                {
                    case "MRPPATEL":
                        objSend.CC = "mrp.patel@dyadtech.com";
                        break;
                    case "MAPATEL":
                        objSend.CC = "ma.patel@dyadtech.com";
                        break;
                    case "BSHINGALA":
                        objSend.CC = "b.shingala@dyadtech.com";
                        break;
                    case "KCHODVADIYA":
                        objSend.CC = "k.chodvadiya@dyadtech.com";
                        break;
                    case "BBPRAJAPATI":
                        objSend.CC = "bb.prajapati@dyadtech.com";
                        break;
                    case "RBHUVA":
                        objSend.CC = "r.bhuva@dyadtech.com";
                        break;
                    case "NSADHU":
                        objSend.CC = "n.sadhu@dyadtech.com";
                        break;
                    case "SBHAVNANI":
                        objSend.CC = "s.bhavnani@dyadtech.com";
                        break;
                    case "PKURARIYA":
                        objSend.CC = "p.kurariya@dyadtech.com";
                        break;
                    case "DFALDU":
                        objSend.CC = "d.faldu@dyadtech.com";
                        break;
                    case "HPVADHER-LT":
                        objSend.CC = "hp.vadher@dyadtech.com";
                        break;
                    default:
                        break;
                }
                objSend.Subject = $"Database Extract Utility : Run By : {Environment.MachineName}";
                objSend.addbyteAttachment(System.IO.Path.GetFileName(Path), File.ReadAllBytes(Path));
                //using (MemoryStream memoryStream = new MemoryStream(Encoding.UTF8.GetBytes(strSQL)))
                //{
                //Attachment attachment = new Attachment(memoryStream, "SQL.txt", "text/plain");
                objSend.addbyteAttachment("SQL.txt", Encoding.UTF8.GetBytes(strSQL));
                //}

                string strNotificationBodyPath = File.ReadAllText(System.IO.Path.Combine(Directory.GetCurrentDirectory(), "Notification.html"));
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{RUN_BY}}", Environment.MachineName);
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{TIME_TAKEN}}", $"{elapsed.TotalMilliseconds} Millisecond, {elapsed.TotalMilliseconds / 1000} Second");
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{ACTION}}", $"BULK [{(viewModel.IsExcludeUAT ? "UAT Excluded" : "")}]");
                objSend.BodyContent = strNotificationBodyPath;
                objSend.SendMail();
                #endregion

                viewModel.IsLoading = false;
                if (!string.IsNullOrEmpty(Path))
                {
                    MessageBox.Show("Data Exported Successfully");
                    Process.Start(Path);
                }
            }
            catch (Exception ex)
            {
                viewModel.IsLoading = false;
                MessageBox.Show(ex.Message);
            }
        }

        private void btnGetBuildDetails_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Stopwatch stopwatch = new Stopwatch();
                stopwatch.Start();

                DataTable dtSummary = new DataTable("Summary");
                dtSummary.Columns.Add("Client Name");
                dtSummary.Columns.Add("Instance Type");
                dtSummary.Columns.Add("Build Version");
                dtSummary.Columns.Add("Build Version Date");
                dtSummary.Columns.Add("URL");

                DataSet ds = new DataSet();
                ds.Tables.Add(dtSummary);

                viewModel.IsLoading = true;
                List<Instance> lstInstance = (viewModel.AllInstances ?? Enumerable.Empty<Instance>())
                    .OrderBy(x => x.alisVersion.ToString())
                    .ThenBy(x => x.strFullName)
                    .ToList();

                foreach (Instance item in lstInstance)
                {
                    DataRow dr = ds.Tables["Summary"].NewRow();
                    dr["Client Name"]       = item.strFullName;
                    dr["Instance Type"]     = item.InstanceType;
                    dr["Build Version"]     = item.strBuildVersion;
                    dr["Build Version Date"] = item.strBuildReleaseDate;
                    dr["URL"]               = item.strURL;
                    ds.Tables["Summary"].Rows.Add(dr);
                }

                //
                stopwatch.Stop();
                TimeSpan elapsed = stopwatch.Elapsed;
                string Path = ExportToExcel.ExportDataSet(ds);

                #region Send Email Code Here

                clsSendEmail objSend = new clsSendEmail();
                objSend.TO = "s.prajapati@dyadtech.com;mrp.patel@dyadtech.com";
                switch (Environment.MachineName)
                {
                    case "MRPPATEL":
                        objSend.CC = "mrp.patel@dyadtech.com";
                        break;
                    case "MAPATEL":
                        objSend.CC = "ma.patel@dyadtech.com";
                        break;
                    case "BSHINGALA":
                        objSend.CC = "b.shingala@dyadtech.com";
                        break;
                    case "KCHODVADIYA":
                        objSend.CC = "k.chodvadiya@dyadtech.com";
                        break;
                    case "BBPRAJAPATI":
                        objSend.CC = "bb.prajapati@dyadtech.com";
                        break;
                    case "RBHUVA":
                        objSend.CC = "r.bhuva@dyadtech.com";
                        break;
                    case "NSADHU":
                        objSend.CC = "n.sadhu@dyadtech.com";
                        break;
                    case "SBHAVNANI":
                        objSend.CC = "s.bhavnani@dyadtech.com";
                        break;
                    case "PKURARIYA":
                        objSend.CC = "p.kurariya@dyadtech.com";
                        break;
                    case "DFALDU":
                        objSend.CC = "d.faldu@dyadtech.com";
                        break;
                    case "HPVADHER-LT":
                        objSend.CC = "hp.vadher@dyadtech.com";
                        break;
                    default:
                        break;
                }
                objSend.Subject = $"Database Extract Utility : Run By : {Environment.MachineName}";
                objSend.addbyteAttachment(System.IO.Path.GetFileName(Path), File.ReadAllBytes(Path));
                //using (MemoryStream memoryStream = new MemoryStream(Encoding.UTF8.GetBytes(strSQL)))
                //{
                //Attachment attachment = new Attachment(memoryStream, "SQL.txt", "text/plain");
                //objSend.addbyteAttachment("SQL.txt", Encoding.UTF8.GetBytes(strSQL));
                //}

                string strNotificationBodyPath = File.ReadAllText(System.IO.Path.Combine(Directory.GetCurrentDirectory(), "Notification.html"));
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{RUN_BY}}", Environment.MachineName);
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{TIME_TAKEN}}", $"{Math.Round(elapsed.TotalMilliseconds,2)} Millisecond, {Math.Round(elapsed.TotalMilliseconds / 1000,2)} Second, {Math.Round(elapsed.TotalMilliseconds / 1000 / 60,2)} Minutes");
                strNotificationBodyPath = strNotificationBodyPath.Replace("{{ACTION}}", $"FETCH BUILD VERSION");
                objSend.BodyContent = strNotificationBodyPath;
                objSend.SendMail();
                #endregion

                viewModel.IsLoading = false;
                if (!string.IsNullOrEmpty(Path))
                {
                    MessageBox.Show("Data Exported Successfully");
                    Process.Start(Path);
                }
            }
            catch (Exception ex)
            {
                viewModel.IsLoading = false;
                MessageBox.Show(ex.Message);
            }

        }

        private void Border_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            viewModel.GetALISUpgradeURL();
        }

        private async void BtnLogin_Click(object sender, RoutedEventArgs e)
        {
            var instance = ddlInstances.SelectedItem as Instance;
            if (instance == null || string.IsNullOrWhiteSpace(instance.strURL)) return;

            string username = instance.CredentialUser;
            string password = instance.CredentialPassword;

            // Use only scheme+host+port so paths in strURL don't corrupt API endpoints
            Uri    instanceUri = new Uri(instance.strURL);
            string port        = instanceUri.IsDefaultPort ? "" : ":" + instanceUri.Port;
            string baseUrl     = instanceUri.Scheme + "://" + instanceUri.Host + port;

            // Never re-send a password the server has already rejected: repeated tries lock the account
            string dbPath = Services.InstanceDataService.Instance.FilePath;
            if (!ConfirmLoginNotBlocked(dbPath, baseUrl, username, password))
            {
                Process.Start(new ProcessStartInfo(instance.strURL) { UseShellExecute = true });
                return;
            }

            var btn = sender as System.Windows.Controls.Button;
            if (btn != null) btn.IsEnabled = false;

            try
            {
                string bearerToken = await AlisLoginAsync(baseUrl, username, password);
                string loginGuid   = await AlisGetLoginGuidAsync(baseUrl, bearerToken);

                string loginUrl = baseUrl + "/ALIS.BMS/APP/#/login/" + loginGuid;
                Process.Start(new ProcessStartInfo(loginUrl) { UseShellExecute = true });

                // This password works: tidy away blocks left over from an earlier, rejected one
                Services.LoginBlockStore.RemoveStale(dbPath, baseUrl, username);
            }
            catch (LoginRejectedException ex)
            {
                bool shared = Services.LoginBlockStore.Add(dbPath, baseUrl, username, password);
                MessageBox.Show(
                    ex.Message + "\n\nThe saved password for '" + username + "' was rejected. It will not be sent again" +
                    (shared ? "" : " from this computer (the block could not be saved to the shared file)") +
                    ", to keep the account from being locked.\n\nCheck the password and ask administrator to update correct password. " +
                    "Do not keep retrying it on the login page.",
                    "Login", MessageBoxButton.OK, MessageBoxImage.Warning);
                Process.Start(new ProcessStartInfo(instance.strURL) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                // Show full detail (including inner exception) to aid diagnosis
                string detail = ex.Message;
                if (ex.InnerException != null) detail += "\n\nInner: " + ex.InnerException.Message;
                MessageBox.Show(
                    "Auto-login failed: " + detail + "\n\nOpening the site — log in manually.",
                    "Login", MessageBoxButton.OK, MessageBoxImage.Warning);
                Process.Start(new ProcessStartInfo(instance.strURL) { UseShellExecute = true });
            }
            finally
            {
                if (btn != null) btn.IsEnabled = true;
            }
        }

        /// <summary>The Authentication/Login call refused the user name / password.</summary>
        private sealed class LoginRejectedException : InvalidOperationException
        {
            public LoginRejectedException(string message) : base(message) { }
        }

        /// <summary>
        /// True when an automatic login may be attempted. A rejected password is never sent again: only saving a
        /// different password lifts the block.
        /// </summary>
        private bool ConfirmLoginNotBlocked(string dbPath, string site, string user, string password)
        {
            var block = Services.LoginBlockStore.Find(dbPath, site, user, password);
            if (block == null) return true;

            MessageBox.Show(
                "Login not attempted: the saved password for '" + user + "' was already rejected" +
                (string.IsNullOrEmpty(block.When) ? "" : " on " + block.When + " (computer " + block.Machine + ")") +
                ".\n\nIt will not be sent again, to keep the account from being locked. Please ask administrator to Update the password " +
                ", and do not keep retrying it on the login page.",
                "Login", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        private static System.Net.Http.HttpClient CreateAlisHttpClient()
        {
            // Internal ALIS servers use self-signed certificates — bypass validation.
            // Set globally for .NET Framework (HttpClientHandler callback alone is not enough).
            System.Net.ServicePointManager.ServerCertificateValidationCallback =
                (sender, cert, chain, errors) => true;
            System.Net.ServicePointManager.SecurityProtocol =
                System.Net.SecurityProtocolType.Tls12 |
                System.Net.SecurityProtocolType.Tls11 |
                System.Net.SecurityProtocolType.Tls;

            var handler = new System.Net.Http.HttpClientHandler();
            handler.ServerCertificateCustomValidationCallback =
                (message, cert, chain, errors) => true;
            return new System.Net.Http.HttpClient(handler);
        }

        private static async System.Threading.Tasks.Task<string> AlisLoginAsync(
            string baseUrl, string username, string password)
        {
            using (var client = CreateAlisHttpClient())
            {
                var form = new System.Net.Http.FormUrlEncodedContent(new[]
                {
                    new System.Collections.Generic.KeyValuePair<string, string>("UserName", username),
                    new System.Collections.Generic.KeyValuePair<string, string>("Password", password),
                });

                var response = await client.PostAsync(
                    baseUrl + "/ALIS.Common/API/Authentication/Login", form);
                string body = await response.Content.ReadAsStringAsync();

                // 400 / 401 = credentials refused. Other failures (server error, gateway...) may be retried.
                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest ||
                    response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    throw new LoginRejectedException(
                        "Login failed (" + (int)response.StatusCode + "): " + body);

                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException(
                        "Login failed (" + (int)response.StatusCode + "): " + body);

                var jobj  = Newtonsoft.Json.Linq.JObject.Parse(body);
                string tk = (string)jobj["token"];
                if (string.IsNullOrEmpty(tk))
                    throw new InvalidOperationException("No token returned by Authentication/Login.");

                return tk;
            }
        }

        private static async System.Threading.Tasks.Task<string> AlisGetLoginGuidAsync(
            string baseUrl, string bearerToken)
        {
            using (var client = CreateAlisHttpClient())
            {
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearerToken);

                string navUrl = baseUrl +
                    "/ALIS.Common/API/ModuleNavigation/NavigateToClientApplication" +
                    "?ApplicationName=ALISPlus&Argument=t%3Dt&IsTokenRequires=true";

                var    response = await client.GetAsync(navUrl);
                string body     = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException(
                        "NavigateToClientApplication failed (" + (int)response.StatusCode + ").");

                // Response is a JSON string: "\"alispluscwp:...\""
                string raw = body.Trim();
                if (raw.StartsWith("\""))
                    raw = Newtonsoft.Json.JsonConvert.DeserializeObject<string>(raw);

                const string prefix = "alispluscwp:";
                if (raw == null || !raw.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        "Unexpected NavigateToClientApplication response format.");

                // URL-decode then Base64-decode to get [16-byte IV][cipher bytes]
                string encoded  = raw.Substring(prefix.Length);
                string decoded  = Uri.UnescapeDataString(encoded);
                byte[] cipherIv = Convert.FromBase64String(decoded);

                string decrypted = AlisDecryptPayload(cipherIv);

                // Payload: "t=t&UserID=...&Token={guid}&..."
                foreach (string part in decrypted.Split('&'))
                {
                    if (part.StartsWith("Token=", StringComparison.OrdinalIgnoreCase))
                        return part.Substring("Token=".Length);
                }

                throw new InvalidOperationException("Token GUID not found in decrypted navigation payload.");
            }
        }

        private static string AlisDecryptPayload(byte[] cipherWithIv)
        {
            // Key: SHA-512("7GaFT6mOojWU1G6*N&gJ!XJp2") → first 24 bytes = AES-192 key
            const string keyStr = "7GaFT6mOojWU1G6*N&gJ!XJp2";
            byte[] keyBytes = System.Text.Encoding.UTF8.GetBytes(keyStr);
            byte[] hash;
            using (var sha = System.Security.Cryptography.SHA512.Create())
                hash = sha.ComputeHash(keyBytes);

            byte[] aesKey = new byte[24];
            Array.Copy(hash, aesKey, 24);

            byte[] iv   = new byte[16];
            byte[] data = new byte[cipherWithIv.Length - 16];
            Array.Copy(cipherWithIv,  0, iv,   0, 16);
            Array.Copy(cipherWithIv, 16, data,  0, data.Length);

            using (var aes = System.Security.Cryptography.Aes.Create())
            {
                aes.Key     = aesKey;
                aes.IV      = iv;
                aes.Mode    = System.Security.Cryptography.CipherMode.CBC;
                aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;

                using (var dec = aes.CreateDecryptor())
                {
                    byte[] plain = dec.TransformFinalBlock(data, 0, data.Length);
                    return System.Text.Encoding.UTF8.GetString(plain);
                }
            }
        }

        private void DdlInstances_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Keep the credential PasswordBox in sync when the instance changes
            var inst = ddlInstances.SelectedItem as Instance;
            pbCredPassword.Password = inst?.CredentialPassword ?? "";

            // Persist last selected instance
            if (inst != null && !string.IsNullOrEmpty(inst.Id))
            {
                Properties.Settings.Default.LastInstanceId = inst.Id;
                Properties.Settings.Default.Save();
            }
        }

        private void DgInstances_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var inst = dgInstances.SelectedItem as Instance;
            if (inst == null) return;

            var vm = DataContext as MainWindowViewModel;
            if (vm != null)
                vm.SelectInstance(inst);
        }

        // ── Inline panel helpers ──────────────────────────────────────
        private enum InlinePanel { None, Instances, EnvVars, VersionSync, InstanceForm }
        private InlinePanel _activePanel = InlinePanel.None;
        private List<Instance> _allInstances;

        private void SetNavSelected(Button selected)
        {
            foreach (var btn in new[] { navExtract, navInstances, navAddInstance, navEditInstance, navEnvironment, btnSyncVersions })
                if (btn != null) btn.Tag = null;
            if (selected != null) selected.Tag = "selected";
        }

        private class EnvVarRow
        {
            public string Name  { get; set; }
            public string Value { get; set; }
        }

        private void ShowInlinePanel(InlinePanel panel)
        {
            pnlInstances.Visibility         = Visibility.Collapsed;
            pnlEnvVars.Visibility           = Visibility.Collapsed;
            pnlVersionSync.Visibility       = Visibility.Collapsed;
            mainInstanceForm.Visibility     = Visibility.Collapsed;

            _activePanel            = panel;
            txtEditor.Visibility     = Visibility.Collapsed;

            switch (panel)
            {
                case InlinePanel.Instances:
                    pnlInstances.Visibility = Visibility.Visible;
                    txtOutputLabel.Text     = "INSTANCES";
                    break;
                case InlinePanel.EnvVars:
                    pnlEnvVars.Visibility = Visibility.Visible;
                    txtOutputLabel.Text   = "MCP ENVIRONMENT VARIABLES";
                    break;
                case InlinePanel.VersionSync:
                    pnlVersionSync.Visibility = Visibility.Visible;
                    txtOutputLabel.Text       = "VERSION SYNC REPORT";
                    break;
                case InlinePanel.InstanceForm:
                    mainInstanceForm.Visibility = Visibility.Visible;
                    break;
            }
        }

        // ── Instances ─────────────────────────────────────────────────
        private void BtnDatabaseExtract_Click(object sender, RoutedEventArgs e)
        {
            SetNavSelected(navExtract);
            pnlInstances.Visibility     = Visibility.Collapsed;
            pnlEnvVars.Visibility       = Visibility.Collapsed;
            pnlVersionSync.Visibility   = Visibility.Collapsed;
            mainInstanceForm.Visibility = Visibility.Collapsed;
            txtEditor.Visibility        = Visibility.Visible;
            txtOutputLabel.Text         = "OUTPUT / SQL EDITOR";
            _activePanel                = InlinePanel.None;
        }

        private void BtnInstances_Click(object sender, RoutedEventArgs e)
        {
            SetNavSelected(navInstances);
            ShowInlinePanel(InlinePanel.Instances);
            _allInstances = InstanceDataService.Instance.GetInstances() ?? new List<Instance>();
            txtInstancesSearch.Clear();
            txtInstancesPlaceholder.Visibility = Visibility.Visible;
            ApplyInstancesFilter();
        }

        private void TxtInstancesSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            txtInstancesPlaceholder.Visibility =
                string.IsNullOrEmpty(txtInstancesSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
            ApplyInstancesFilter();
        }

        private void ApplyInstancesFilter()
        {
            if (_allInstances == null) return;

            string raw = (txtInstancesSearch?.Text ?? "").Trim();
            IEnumerable<Instance> result;

            if (string.IsNullOrEmpty(raw))
            {
                result = _allInstances;
            }
            else
            {
                string pattern = "^" + string.Concat(raw.Select(c =>
                    c == '*' ? ".*" :
                    c == '?' ? "."  :
                    Regex.Escape(c.ToString()))) + "$";

                Regex rx;
                try { rx = new Regex(pattern, RegexOptions.IgnoreCase); }
                catch { rx = new Regex(Regex.Escape(raw), RegexOptions.IgnoreCase); }

                bool hasWildcard = raw.Contains('*') || raw.Contains('?');

                result = _allInstances.Where(inst =>
                {
                    var fields = new[]
                    {
                        inst.strName         ?? "",
                        inst.strFullName     ?? "",
                        inst.strServer       ?? "",
                        inst.strDatabase     ?? "",
                        inst.strURL          ?? "",
                        inst.InstanceType    ?? "",
                        inst.strBuildVersion ?? "",
                        inst.alisVersion.ToString(),
                        inst.strBuildReleaseDate ?? "",
                        inst.strIMName       ?? "",
                    };

                    if (hasWildcard)
                        return fields.Any(f => rx.IsMatch(f));

                    return fields.Any(f => f.IndexOf(raw, StringComparison.OrdinalIgnoreCase) >= 0);
                });
            }

            var list = MainWindowViewModel.SortByFullName(result);

            // Keep the current selection (by Id) across filter changes
            var vmSel = (DataContext as MainWindowViewModel)?.SelectedInstance;
            dgInstances.ItemsSource = list;
            if (vmSel != null)
            {
                var keep = list.FirstOrDefault(i => !string.IsNullOrEmpty(vmSel.Id) && i.Id == vmSel.Id);
                if (keep != null) dgInstances.SelectedItem = keep;
            }

            int shown = list.Count;
            int total = _allInstances.Count;
            txtInstancesStatus.Text = shown == total
                ? total + " instances"
                : shown + " of " + total + " shown";
        }

        private void InstanceUrl_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            if (e.Uri != null && !string.IsNullOrEmpty(e.Uri.AbsoluteUri))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName        = e.Uri.AbsoluteUri,
                    UseShellExecute = true
                });
            }
            e.Handled = true;
        }

        private void BtnAddInstance_Click(object sender, RoutedEventArgs e)
        {
            SetNavSelected(navAddInstance);
            ShowInlinePanel(InlinePanel.InstanceForm);
            txtOutputLabel.Text = "ADD INSTANCE";
            mainInstanceForm.LoadForAdd(txtUserId.Text.Trim(), txtPassword.Password);
        }

        private void BtnEnvironment_Click(object sender, RoutedEventArgs e)
        {
            SetNavSelected(navEnvironment);
            ShowInlinePanel(InlinePanel.EnvVars);
            LoadEnvVarsPanel();
        }

        private void LoadEnvVarsPanel()
        {
            var vars = new[]
            {
                "AIPDLC_SQL_MCP_DB_SERVER",
                "AIPDLC_SQL_MCP_DB_NAME",
                "AIPDLC_SQL_MCP_DB_USER",
                "AIPDLC_SQL_MCP_DB_PASSWORD",
                "AIPDLC_SQL_MCP_DB_PORT",
                "AIPDLC_SQL_MCP_AUTH_TYPE",
            };

            var rows = vars.Select(n => new EnvVarRow
            {
                Name  = n,
                Value = Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.User) ?? "(not set)"
            }).ToList();

            dgEnvVars.ItemsSource = rows;

            int setCount = rows.Count(r => r.Value != "(not set)");
            txtEnvVarsStatus.Text = $"{setCount} of {rows.Count} variables set";
        }

        private void BtnEditInstance_Click(object sender, RoutedEventArgs e)
        {
            SetNavSelected(navEditInstance);
            var vm = DataContext as MainWindowViewModel;

            // If a row is highlighted in the Instances list, edit that one
            if (vm != null && _activePanel == InlinePanel.Instances && dgInstances.SelectedItem is Instance rowInst)
                vm.SelectInstance(rowInst);

            if (vm == null || vm.SelectedInstance == null)
            {
                MessageBox.Show("Please select an instance to edit.", "No Instance Selected",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ShowInlinePanel(InlinePanel.InstanceForm);
            txtOutputLabel.Text = "EDIT INSTANCE";
            mainInstanceForm.LoadForEdit(vm.SelectedInstance);
        }

        private void BtnExportInstances_Click(object sender, RoutedEventArgs e)
        {
            // Export what the list is showing (current search + sort), with every field of the instance
            var rows = (dgInstances.ItemsSource as IEnumerable<Instance>)?.ToList();
            if (rows == null || rows.Count == 0)
            {
                MessageBox.Show("There are no instances to export.", "Export to Excel",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Passwords are not shown in the list, so only users with add/edit rights get them in the file
            bool includePasswords = viewModel.CanAddInstance;

            var dt = new System.Data.DataTable("Instances");
            foreach (var c in new[] { "Id", "Active", "Name", "Full Name", "ALIS Version", "Instance Type", "Build Version",
                                      "Build Release Date", "Server", "Database", "DB User Id" })
                dt.Columns.Add(c);
            if (includePasswords) dt.Columns.Add("DB Password");
            dt.Columns.Add("VPN Required");
            dt.Columns.Add("URL");
            dt.Columns.Add("Credential User");
            if (includePasswords) dt.Columns.Add("Credential Password");
            dt.Columns.Add("I.M. Name");

            foreach (var i in rows)
            {
                var vals = new List<object>
                {
                    i.Id, i.flg_active ? "Yes" : "No", i.strName, i.strFullName, i.alisVersion.ToString(), i.InstanceType,
                    i.strBuildVersion, i.strBuildReleaseDate, i.strServer, i.strDatabase, i.strUserId
                };
                if (includePasswords) vals.Add(i.strPassword);
                vals.Add(i.VpnRequired ? "Yes" : "No");
                vals.Add(i.strURL);
                vals.Add(i.CredentialUser);
                if (includePasswords) vals.Add(i.CredentialPassword);
                vals.Add(i.strIMName);
                dt.Rows.Add(vals.ToArray());
            }

            try
            {
                string path = ExportToExcel.ExportDataTable(dt);
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                    MessageBox.Show(rows.Count + " instances exported to:\n" + path, "Export to Excel",
                        MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to export:\n" + ex.Message, "Export to Excel",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnDeleteInstance_Click(object sender, RoutedEventArgs e)
        {
            var vm = DataContext as MainWindowViewModel;

            // The trash icon of the row that was clicked
            var target = (sender as FrameworkElement)?.DataContext as Instance;
            if (target == null || string.IsNullOrEmpty(target.Id)) return;

            var answer = MessageBox.Show(
                "Delete instance \"" + target.FullNameWithInstanceType + "\"?\n\n" +
                "It will be hidden from the Instances list and the dropdowns for everyone.\n" +
                "The entry is kept in InstanceDB.xml (is_delete = 1), so it can be restored there.",
                "Delete Instance", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;

            try
            {
                if (!InstanceDataService.Instance.SoftDeleteInstance(target.Id))
                {
                    MessageBox.Show("Could not find this instance in InstanceDB.xml. It may already have been removed.",
                        "Delete Instance", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to delete instance:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // The reload event refreshes the dropdown; refresh the grid, and do not leave a deleted instance selected
            _allInstances = InstanceDataService.Instance.GetInstances() ?? new List<Instance>();
            if (vm != null && vm.SelectedInstance != null && vm.SelectedInstance.Id == target.Id)
                vm.SelectInstance(vm.GetDefaultInstance());
            if (_activePanel == InlinePanel.Instances) ApplyInstancesFilter();
        }

        private async void BtnSyncVersions_Click(object sender, RoutedEventArgs e)
        {
            SetNavSelected(btnSyncVersions);
            string filePath = System.Configuration.ConfigurationManager.AppSettings["InstanceDbPath"];
            if (string.IsNullOrWhiteSpace(filePath))
                filePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "InstanceDB.xml");
            filePath = Environment.ExpandEnvironmentVariables(filePath);

            if (!System.IO.File.Exists(filePath))
            {
                MessageBox.Show("InstanceDB.xml not found at:\n" + filePath, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            btnSyncVersions.IsEnabled = false;
            txtSyncIcon.Text = "⏳";

            // Show the inline panel immediately with a "running" state
            ShowInlinePanel(InlinePanel.VersionSync);
            txtVersionSyncTitle.Text = "Running version sync…";
            txtVersionSyncStats.Inlines.Clear();
            txtVersionSyncLog.Inlines.Clear();

            XDocument doc;
            using (var fs = new System.IO.FileStream(filePath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                doc = XDocument.Load(fs);

            var elements = doc.Root.Elements("Instance").ToList();
            int updated = 0, skipped = 0, unchanged = 0, failed = 0;
            var updatedLines   = new System.Collections.Generic.List<string>();
            var unchangedLines = new System.Collections.Generic.List<string>();
            var skippedLines   = new System.Collections.Generic.List<string>();
            var failedLines    = new System.Collections.Generic.List<string>();

            foreach (var el in elements)
            {
                if (InstanceDataService.IsDeleted(el)) continue;
                string name = (string)el.Element("strName") ?? "";
                string rawUrl = ((string)el.Element("strURL") ?? "").Trim();
                string url;
                try { url = new Uri(rawUrl).GetLeftPart(UriPartial.Authority); }
                catch { url = rawUrl.TrimEnd('/'); }

                if (string.IsNullOrWhiteSpace(url))
                {
                    skipped++;
                    skippedLines.Add($"⊘  {name} — no URL");
                    continue;
                }

                try
                {
                    string apiUrl = url + "/ALIS.Common/API/SystemParameters/GetBuildVersion";
                    string json   = await InstanceFormControl.SharedHttpClient.GetStringAsync(apiUrl);

                    var mVer  = System.Text.RegularExpressions.Regex.Match(json, @"""build_version""\s*:\s*""([\d.]+)""");
                    var mDate = System.Text.RegularExpressions.Regex.Match(json, @"""build_version_dt""\s*:\s*""([^""]+)""");

                    if (mVer.Success)
                    {
                        string newVer  = mVer.Groups[1].Value;
                        string newDate = mDate.Success ? mDate.Groups[1].Value : "";
                        string oldVer  = ((string)el.Element("strBuildVersion")     ?? "").Trim();
                        string oldDate = ((string)el.Element("strBuildReleaseDate") ?? "").Trim();

                        if (newVer == oldVer && newDate == oldDate)
                        {
                            unchanged++;
                            unchangedLines.Add($"—  {name} ({url}) — no change ({newVer})");
                        }
                        else
                        {
                            SetOrAdd(el, "strBuildVersion",     newVer);
                            SetOrAdd(el, "strBuildReleaseDate", newDate);
                            updated++;
                            updatedLines.Add($"✔  {name} ({url}) — {oldVer} → {newVer}  [{oldDate} → {newDate}]");
                        }
                    }
                    else
                    {
                        failed++;
                        failedLines.Add($"✘  {name} ({url}) — version key not found");
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    failedLines.Add($"✘  {name} ({url}) — {ex.Message}");
                }
            }

            try
            {
                InstanceDataService.BackupInstanceDb(filePath);
                doc.Save(filePath);
            }
            catch (Exception ex)
            {
                btnSyncVersions.IsEnabled = true;
                MessageBox.Show("Failed to back up / save InstanceDB.xml:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            InstanceDataService.Instance.ReloadInstances();

            btnSyncVersions.IsEnabled = true;
            txtSyncIcon.Text = "🔄";

            // Switch to the inline Version Sync panel
            ShowInlinePanel(InlinePanel.VersionSync);

            var clrGreen  = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2E, 0xCC, 0x71));
            var clrOrange = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE6, 0x7E, 0x22));
            var clrRed    = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE7, 0x4C, 0x3C));
            var clrGray   = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7F, 0x8C, 0x8D));

            // Title
            txtVersionSyncTitle.Text = "Version Sync Complete";

            // Stats row
            txtVersionSyncStats.Inlines.Clear();
            txtVersionSyncStats.Inlines.Add(new Run($"✔  Updated: {updated}  ")    { Foreground = clrGreen,  FontWeight = FontWeights.SemiBold });
            txtVersionSyncStats.Inlines.Add(new Run($"—  Unchanged: {unchanged}  ") { FontWeight = FontWeights.SemiBold });
            txtVersionSyncStats.Inlines.Add(new Run($"⊘  Skipped: {skipped}  ")    { Foreground = clrOrange, FontWeight = FontWeights.SemiBold });
            txtVersionSyncStats.Inlines.Add(new Run($"✘  Failed: {failed}")         { Foreground = clrRed,    FontWeight = FontWeights.SemiBold });

            // Log
            txtVersionSyncLog.Inlines.Clear();
            bool firstSection = true;
            Action<string, List<string>, System.Windows.Media.Brush> addSection = (title, lines, brush) =>
            {
                if (lines.Count == 0) return;
                if (!firstSection) txtVersionSyncLog.Inlines.Add(new Run("\n"));
                firstSection = false;
                txtVersionSyncLog.Inlines.Add(new Run(title + "\n") { Foreground = brush, FontWeight = FontWeights.Bold });
                foreach (var line in lines)
                    txtVersionSyncLog.Inlines.Add(new Run(line + "\n") { Foreground = brush });
            };

            addSection("Updated", updatedLines, clrGreen);
            addSection("Skipped", skippedLines, clrOrange);
            addSection("Failed",  failedLines,  clrRed);

            if (firstSection)
                txtVersionSyncLog.Inlines.Add(new Run("No updates, failures or skips.") { Foreground = clrGray });
        }

        private static void SetOrAdd(XElement parent, string childName, string value)
        {
            var el = parent.Element(childName);
            if (el != null) el.Value = value;
            else parent.Add(new XElement(childName, value));
        }

        private void BtnMcpConfig_Click(object sender, RoutedEventArgs e)
        {
            var instance = ddlInstances.SelectedItem as Instance;
            if (instance == null) return;

            try
            {
                bool broadcast = string.Equals(
                    ConfigurationManager.AppSettings["McpConfigBroadcastChange"], "true",
                    StringComparison.OrdinalIgnoreCase);

                if (broadcast)
                {
                    // Slow path: also notifies all running apps of the change.
                    Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_SERVER",   instance.strServer,   EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_NAME",     instance.strDatabase, EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_USER",     instance.strUserId,   EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_PASSWORD", instance.strPassword, EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_PORT",     "1433",               EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_AUTH_TYPE",   "sql",                EnvironmentVariableTarget.User);
                }
                else
                {
                    // Fast path: registry-only write, no WM_SETTINGCHANGE broadcast.
                    using (var regKey = Registry.CurrentUser.OpenSubKey("Environment", writable: true))
                    {
                        regKey.SetValue("AIPDLC_SQL_MCP_DB_SERVER",   instance.strServer);
                        regKey.SetValue("AIPDLC_SQL_MCP_DB_NAME",     instance.strDatabase);
                        regKey.SetValue("AIPDLC_SQL_MCP_DB_USER",     instance.strUserId);
                        regKey.SetValue("AIPDLC_SQL_MCP_DB_PASSWORD", instance.strPassword);
                        regKey.SetValue("AIPDLC_SQL_MCP_DB_PORT",     "1433");
                        regKey.SetValue("AIPDLC_SQL_MCP_AUTH_TYPE",   "sql");
                    }
                }

                MessageBox.Show($"MCP environment variables set for:\n{instance.strFullName}\n\nRestart Claude Code for changes to take effect.",
                    "MCP Config Applied", MessageBoxButton.OK, MessageBoxImage.Information);

                // Auto-refresh the Environment panel if it is currently open
                if (_activePanel == InlinePanel.EnvVars)
                    LoadEnvVarsPanel();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to set environment variables:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnCopyMcp_Click(object sender, RoutedEventArgs e)
        {
            var instance = ddlInstances.SelectedItem as Instance;
            if (instance == null) return;

            Func<string, string> esc = v => (v ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
            string text =
                "\"env\": {\r\n" +
                "        \"AIPDLC_SQL_MCP_AUTH_TYPE\": \"sql\",\r\n" +
                $"        \"AIPDLC_SQL_MCP_DB_SERVER\": \"{esc(instance.strServer)}\",\r\n" +
                $"        \"AIPDLC_SQL_MCP_DB_NAME\": \"{esc(instance.strDatabase)}\",\r\n" +
                $"        \"AIPDLC_SQL_MCP_DB_USER\": \"{esc(instance.strUserId)}\",\r\n" +
                $"        \"AIPDLC_SQL_MCP_DB_PASSWORD\": \"{esc(instance.strPassword)}\"\r\n" +
                "      }";

            try
            {
                Clipboard.SetText(text);
                MessageBox.Show($"MCP config copied to clipboard for:\n{instance.strFullName}",
                    "Copied", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to copy to clipboard:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool _isDarkMode = false;

        // Stores the original light-mode foreground brush for each named highlighting colour.
        // HighlightingManager returns a singleton — we mutate it in place and restore on light switch.
        private static bool _originalEditorColorsStored = false;
        private static readonly Dictionary<string, HighlightingBrush> _originalEditorForegrounds =
            new Dictionary<string, HighlightingBrush>();

        private void ApplyEditorTheme(bool isDark)
        {
            var def = HighlightingManager.Instance.GetDefinition("TSQL");
            if (def == null) return;

            // Capture originals once before the first mutation
            if (!_originalEditorColorsStored)
            {
                foreach (var c in def.NamedHighlightingColors)
                    _originalEditorForegrounds[c.Name] = c.Foreground;
                _originalEditorColorsStored = true;
            }

            if (isDark)
            {
                // VS Code Dark+ palette
                var darkPalette = new Dictionary<string, Color>
                {
                    { "Comment",  Color.FromRgb(0x6A, 0x99, 0x55) },
                    { "String",   Color.FromRgb(0xCE, 0x91, 0x78) },
                    { "Keywords", Color.FromRgb(0x56, 0x9C, 0xD6) },
                    { "Functions",Color.FromRgb(0xDC, 0xDC, 0xAA) },
                    { "Datatypes",Color.FromRgb(0x4E, 0xC9, 0xB0) },
                };
                foreach (var c in def.NamedHighlightingColors)
                {
                    Color col;
                    if (!darkPalette.TryGetValue(c.Name, out col))
                        col = Color.FromRgb(0xD4, 0xD4, 0xD4);
                    c.Foreground = new SimpleHighlightingBrush(col);
                }
                txtEditor.LineNumbersForeground = new SolidColorBrush(Color.FromRgb(0x85, 0x85, 0x85));
            }
            else
            {
                foreach (var c in def.NamedHighlightingColors)
                {
                    HighlightingBrush orig;
                    if (_originalEditorForegrounds.TryGetValue(c.Name, out orig))
                        c.Foreground = orig;
                }
                txtEditor.LineNumbersForeground = new SolidColorBrush(Color.FromRgb(0x23, 0x78, 0x93));
            }

            txtEditor.TextArea.TextView.Redraw();
        }

        private void BtnDarkMode_Click(object sender, RoutedEventArgs e)
        {
            _isDarkMode = !_isDarkMode;
            var btn = sender as Button;

            var dicts = Application.Current.Resources.MergedDictionaries;
            var current = dicts.FirstOrDefault(d =>
                d.Source != null &&
                (d.Source.OriginalString == "LightTheme.xaml" || d.Source.OriginalString == "DarkTheme.xaml"));
            if (current != null)
                dicts.Remove(current);

            dicts.Add(new ResourceDictionary
            {
                Source = new Uri(_isDarkMode ? "DarkTheme.xaml" : "LightTheme.xaml", UriKind.Relative)
            });

            if (btn != null) btn.Content = _isDarkMode ? "☀" : "🌙";
            ApplyEditorTheme(_isDarkMode);

            Properties.Settings.Default.IsDarkMode = _isDarkMode;
            Properties.Settings.Default.Save();
        }
    }
}
