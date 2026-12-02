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
            viewModel = new MainWindowViewModel();
            this.DataContext = viewModel;
            SetEyeIcon(closed: true);
            SetCopyIcon(copy: true);
            SearchPanel.Install(txtEditor);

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

        private async void btnCheckConnection_Click(object sender, RoutedEventArgs e)
        {

            string s = string.Empty;
            try
            {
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
                        SqlCommand sqlCommand = new SqlCommand("SELECT 1;", sqlConnection);
                        sqlCommand.CommandType = CommandType.Text;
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

        private async void btnExtractData_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string strSQL = txtEditor.Text;
                DataTable dt = new DataTable(viewModel.SelectedInstance.strName);
                if (string.IsNullOrEmpty(strSQL))
                {
                    MessageBox.Show("Please write SQL Query to extract data");
                    return;
                }

                string strSQLUpper = strSQL.ToUpper();

                // Block any DML / DDL
                if (strSQLUpper.Contains("INSERT ") || strSQLUpper.Contains("UPDATE ")
                    || strSQLUpper.Contains("DELETE ") || strSQLUpper.Contains("TRUNCATE ")
                    || strSQLUpper.Contains("DROP ") || strSQLUpper.Contains("ALTER ")
                    || strSQLUpper.Contains("CREATE ") || strSQLUpper.Contains("EXEC ")
                    || strSQLUpper.Contains("EXECUTE "))
                {
                    MessageBox.Show("Only SELECT statements are allowed. DML and DDL are not permitted.",
                        "Invalid SQL", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Must be a SELECT query
                if (!(strSQLUpper.Contains("SELECT") && strSQLUpper.Contains("FROM")))
                {
                    MessageBox.Show("Query must contain SELECT and FROM.",
                        "Invalid SQL", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // NOLOCK must appear somewhere (supports CTEs, subqueries, complex joins)
                if (!strSQLUpper.Contains("NOLOCK"))
                {
                    MessageBox.Show("All table references must use WITH(NOLOCK).",
                        "Missing NOLOCK", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }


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
                string strSQL = txtEditor.Text.ToUpper();
                if (string.IsNullOrEmpty(strSQL))
                {
                    MessageBox.Show("Please write SQL Query to extract data");
                    return;
                }

                //if (strSQL.Contains("*") || strSQL.Contains("INSERT ")
                //    || strSQL.Contains("UPDATE ") || strSQL.Contains("DELETE ")
                //    || strSQL.Contains("TRUNCATE ") ||

                //    //!(strSQL.Contains("SELECT") && strSQL.Contains("FROM") && strSQL.Contains("WHERE")) ||
                //    !(strSQL.Contains("SELECT") && strSQL.Contains("FROM")) ||
                //    !CommonFunction.CheckSQLHasNoLock(txtEditor.Text.ToUpper())
                //    )
                //{
                //    MessageBox.Show("Please enter valid sql. Only select statement will work (with NOLOCK handeled)");
                //    return;
                //}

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

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            e.Handled = true;
        }

        private void Border_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            viewModel.GetALISUpgradeURL();
        }

        private void btnNSMQR_Click(object sender, RoutedEventArgs e)
        {
            string uri = "aliscwp:Alis%3dQT4%2bLAveSFj8XvDiLHOo%2fuw29JMHMZ7%2bY%2feNgv9uyRwkCGCEvUfUYQY5%2bG7s4EMmr99uCL8WU5f%2fdQxAXFweL7%2bwNuGz4Kv7DiZgYbHjHiSU%2bKIHronz7F9yIP%2fJcFU8FYNvaFi1VGuWaNfOZZPgE%2byAjoOCjjXs53dLKEIw45MUZPgCMQtlqSbZ%2f%2fliDeWxNix0J%2fK0%2fv4s%2fppb0mSlxtFY4mqk2Iy7UkC9oRPCD2BJhWr7BPiluecS1HXLk85wrxBDU6sQ%2f3zvimjjYgmVLmHeRjYH4UNzCmuMyhb9Sfgxs9ZPhLOMKsRnAOjJiqjp20W6iu%2fifX3DCvVjSUZ18Rcuav3e7l8tdfX0fGOhjNLdQRfZIoj3Np75ijDYy5yM66QWw0WKbuJG5buupclwFunWuykEKAHSrNsEBjqGfLi%2b54a0h%2f8xSyEsu0vym2FfvchfJ10O4DcCTyzTaujbiyZL4j%2baO3o5o%2bYeX3DBOXPLRq75yWWzeUU%2bUFtiBy%2bitRqhcqDVgkPrJWJFM%2b2xC5OF5yVQTo1VmrCJ97wIbVQuIJ4ay4nxGq1OAsK7JYTMqi5ef6%2b1Z3bcRLitrI6Wj27UxgPmGdIcKbiueLUY5OWdE3QuF3xcX8cDmFdixhAykWaS3jbHPow16wm3yjbCVvlD2%2bWIpXQeGAWY6oTPd34%3d";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }

        private void btnTIEQR_Click(object sender, RoutedEventArgs e)
        {
            string uri = "aliscwp:Alis%3dyZWHlnH5H%2fiCWsZSGDGK5LWMmtRG7vOQGvB7fSOWx9%2fOdB6Y3DdOGsXnLszEkuViRpHwZCDjDq19sAjSCysPpvdK5h8V4ToLpIR0QWqUSIGHWMaI1XeXZSyFrpGQfT3mB%2bmRd5DyZdjWDlqUr%2fRXFdMxToZMWTdh7c3AON13b2AKcqe9IcNoOVFQY%2bVmb%2fWwsvIsuLJECo24T2Wwp73r%2f4XWziOlYguvhD4KgZ3Uj3tnRdpeFXtoX%2bNPArBTnG0YwzGJeDo7tg8LBCri1jgM2kWvpDSUit7warU2%2bcYFw6sPKNnRoejyebLrT97cvO0%2b%2fgIWJo9wIy5RpWtlQFFEcU2I37%2f84iBIzSQdrk0f%2bB2LLRbU4PmMqHexLQH%2f12wUz7JZV60nD7LyHQVA85kQeBcnhpR1GwdIajsXFcFPtWKPM%2fjBsaqvoIj%2fmeFjZA%2buycpzkHd2yIzeJJInUnpfMk8iNz%2fI%2bwp99cM%2f2EYBo%2bprjrHq%2f6GCpToiSQWIeOfYE%2blFpAK4ArdjBaOZcR3N88VQ1Yp6PmaCvxZY%2bqVjCdD9xjDmFpLauRlYeLoMqUDNrWMs7iEUMVKhdBw72s02fi4drUfjDHhh6xXt8eEwzJUWTdknoKSDrDa%2fV5KY94P5";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });

        }
      

        private void btnWestcapQR_Click(object sender, RoutedEventArgs e)
        {
            string uri = "aliscwp:Alis%3dQT4%2bLAveSFj8XvDiLHOo%2fnHu8pf3xlSUJwW34WsosGfMkOtKUDF5Rwh5cZlarZHpLHrv0ZlPBhWdwLT5WXmyXwg1xh0AVrYZbwteO57FWWWgokwCG5wU2R6BhXDM0ecsaOkHDQAzly9fkff4Ia%2fhQ3%2f2NRV0lsXZA%2fB5YiRCKzuIs87tHcSniF%2fYK1d7gszzJhIBOq1Df60dFErTfvvVlVRWfQ02CBjShSrBQzkpcDVXvFpcYqpVdslB76ImWbMlQGW%2bGJSpbOTNm9IAVMYPmeaQOPaSWz2nHnD%2bHVLwDOQeWN%2bySdS6sU9Tqxvt0Q6m5jpI8jtntCrXnzm96gKK2M1u4rJNclL0pWN6Tp4EE1Wvma7vdOs%2bID0yoV%2bdEzBaH5KCUHBTdF2wDs%2bx%2buoupiPXk4DO6AAo%2f29Td8r4fyM%2bwpLND8m7jlRm2NGQ2uuadhBwaF36jvPJq%2b%2bOqwHugTj9nbIA2rad5%2fo%2b%2bz%2bhBIccxh8UVT5TVzo5ahj%2f52msllUbmL52%2fHg3Y34d6beUlZoNj8gzC7kaQzxzs%2bizrnQIKLlr%2f67DngoIxtcYAbNVUEeawAe%2fGr9ShDJiJ6dXB9DVeNpcRjH6rh8J%2bx8xbHgzjWciwpoymSKPJNYMVJZjf49bpAKtWO%2bqIKIFqO0qiQ%3d%3d";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }

        private void BtnLogin_Click(object sender, RoutedEventArgs e)
        {
            var instance = ddlInstances.SelectedItem as Instance;
            if (instance == null || string.IsNullOrWhiteSpace(instance.strURL)) return;

            // Parse credentials — support "user/pass", "user:pass", "user / pass", "user | pass"
            string raw = instance.strCredentials ?? "";
            string username = string.Empty;
            string password = raw;

            foreach (var sep in new[] { " / ", " | ", ":", "/" })
            {
                int idx = raw.IndexOf(sep, StringComparison.Ordinal);
                if (idx > 0)
                {
                    username = raw.Substring(0, idx).Trim();
                    password = raw.Substring(idx + sep.Length).Trim();
                    break;
                }
            }

            // Open the site in the default browser
            Process.Start(new ProcessStartInfo(instance.strURL) { UseShellExecute = true });

            // Show always-on-top credential helper so user can copy username + password
            new LoginHelperWindow(instance.strFullName, username, password) { Owner = this }.Show();
        }

        private bool _credPwdVisible = false;

        private void DdlInstances_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Keep PasswordBox in sync when instance changes; reset to masked view
            _credPwdVisible = false;
            txtCredPwdEye.Text       = "👁";
            pbCredPassword.Visibility = Visibility.Visible;
            tbCredPassword.Visibility = Visibility.Collapsed;

            var inst = ddlInstances.SelectedItem as Instance;
            pbCredPassword.Password = inst?.CredentialPassword ?? "";
        }

        private void BtnCredPwdToggle_Click(object sender, RoutedEventArgs e)
        {
            _credPwdVisible = !_credPwdVisible;
            if (_credPwdVisible)
            {
                pbCredPassword.Visibility = Visibility.Collapsed;
                tbCredPassword.Visibility = Visibility.Visible;
                txtCredPwdEye.Text = "🙈";
            }
            else
            {
                pbCredPassword.Visibility = Visibility.Visible;
                tbCredPassword.Visibility = Visibility.Collapsed;
                txtCredPwdEye.Text = "👁";
            }
        }

        private void BtnCredPwdCopy_Click(object sender, RoutedEventArgs e)
        {
            string pwd = pbCredPassword.Password;
            if (string.IsNullOrEmpty(pwd)) return;
            Clipboard.SetText(pwd);
            // Brief visual feedback
            txtCredPwdCopyIcon.Text = "✔";
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            timer.Tick += (s, _) => { txtCredPwdCopyIcon.Text = "📋"; timer.Stop(); };
            timer.Start();
        }

        private void BtnAddInstance_Click(object sender, RoutedEventArgs e)
        {
            new AddInstanceWindow(txtUserId.Text.Trim(), txtPassword.Password) { Owner = this }.ShowDialog();
        }

        private void BtnEnvironment_Click(object sender, RoutedEventArgs e)
        {
            new EnvironmentWindow { Owner = this }.ShowDialog();
        }

        private void BtnEditInstance_Click(object sender, RoutedEventArgs e)
        {
            var vm = DataContext as MainWindowViewModel;
            if (vm == null || vm.SelectedInstance == null)
            {
                MessageBox.Show("Please select an instance to edit.", "No Instance Selected",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dlg = new AddInstanceWindow(vm.SelectedInstance) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                // Defer reselect so the ViewModel finishes propagating the reload first
                int idx = ddlInstances.SelectedIndex;
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() =>
                    {
                        ddlInstances.SelectedIndex = -1;
                        ddlInstances.SelectedIndex = idx;
                    }));
            }
        }

        private async void BtnSyncVersions_Click(object sender, RoutedEventArgs e)
        {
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

            XDocument doc;
            using (var fs = new System.IO.FileStream(filePath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                doc = XDocument.Load(fs);

            var elements = doc.Root.Elements("Instance").ToList();
            int updated = 0, skipped = 0, unchanged = 0, failed = 0;
            var log = new System.Text.StringBuilder();

            foreach (var el in elements)
            {
                string name = (string)el.Element("strName") ?? "";
                string rawUrl = ((string)el.Element("strURL") ?? "").Trim();
                string url;
                try { url = new Uri(rawUrl).GetLeftPart(UriPartial.Authority); }
                catch { url = rawUrl.TrimEnd('/'); }

                if (string.IsNullOrWhiteSpace(url)) { skipped++; log.AppendLine($"⊘ {name} — no URL"); continue; }

                try
                {
                    string apiUrl = url + "/ALIS.Common/API/SystemParameters/GetBuildVersion";
                    string json   = await AddInstanceWindow.SharedHttpClient.GetStringAsync(apiUrl);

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
                            // unchanged entries intentionally omitted from log
                        }
                        else
                        {
                            SetOrAdd(el, "strBuildVersion",     newVer);
                            SetOrAdd(el, "strBuildReleaseDate", newDate);
                            updated++;
                            log.AppendLine($"✔ {name} ({url}) — {oldVer} → {newVer}  [{oldDate} → {newDate}]");
                        }
                    }
                    else
                    {
                        failed++;
                        log.AppendLine($"✘ {name} ({url}) — version key not found");
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    log.AppendLine($"✘ {name} ({url}) — {ex.Message}");
                }
            }

            doc.Save(filePath);
            InstanceDataService.Instance.ReloadInstances();

            btnSyncVersions.IsEnabled = true;
            txtSyncIcon.Text = "🔄";

            var resultWin = new Window
            {
                Title = "Version Sync Report",
                Width = 750, Height = 540,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.CanResize,
                Background = System.Windows.Media.Brushes.White,
                Foreground = System.Windows.Media.Brushes.Black
            };

            var outer = new System.Windows.Controls.Grid { Margin = new Thickness(12) };
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header summary
            var header = new TextBlock
            {
                Text = "Version Sync Complete",
                FontSize = 15, FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.Black,
                Margin = new Thickness(0, 0, 0, 6)
            };
            System.Windows.Controls.Grid.SetRow(header, 0);

            // Stats row — coloured inline runs
            var stats = new TextBlock { FontSize = 13, Margin = new Thickness(0, 0, 0, 10) };
            stats.Inlines.Add(new Run($"✔  Updated: {updated}") { Foreground = updated > 0 ? System.Windows.Media.Brushes.Green : System.Windows.Media.Brushes.Black });
            stats.Inlines.Add(new Run("     "));
            stats.Inlines.Add(new Run($"—  Unchanged: {unchanged}") { Foreground = System.Windows.Media.Brushes.DimGray });
            stats.Inlines.Add(new Run("     "));
            stats.Inlines.Add(new Run($"⊘  Skipped: {skipped}") { Foreground = System.Windows.Media.Brushes.DarkOrange });
            stats.Inlines.Add(new Run("     "));
            stats.Inlines.Add(new Run($"✘  Failed: {failed}") { Foreground = failed > 0 ? System.Windows.Media.Brushes.OrangeRed : System.Windows.Media.Brushes.Black });
            System.Windows.Controls.Grid.SetRow(stats, 1);

            // Scrollable log — ScrollViewer fills the * row reliably
            var logText = new TextBlock
            {
                Text = log.ToString(),
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = System.Windows.Media.Brushes.Black,
                Margin = new Thickness(4)
            };
            var sv = new ScrollViewer
            {
                Content = logText,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = System.Windows.Media.Brushes.White,
                BorderBrush = System.Windows.Media.Brushes.LightGray,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2)
            };
            System.Windows.Controls.Grid.SetRow(sv, 2);

            var closeBtn = new System.Windows.Controls.Button
            {
                Content = "Close", Width = 90, Height = 30,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            closeBtn.Click += (s, ev) => resultWin.Close();
            System.Windows.Controls.Grid.SetRow(closeBtn, 3);

            outer.Children.Add(header);
            outer.Children.Add(stats);
            outer.Children.Add(sv);
            outer.Children.Add(closeBtn);
            resultWin.Content = outer;
            resultWin.ShowDialog();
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
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to set environment variables:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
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

        // Utility to normalize strings for comparison
        private string Normalize(string s)
        {
            return System.Net.WebUtility.HtmlDecode(s ?? "").Trim();
        }
        // Add handler for Upload Excel button
        private void btnUploadExcel_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog();
            openFileDialog.Filter = "Excel Files (*.xlsx;*.xls)|*.xlsx;*.xls";
            if (openFileDialog.ShowDialog() == true)
            {
                string excelPath = openFileDialog.FileName;
                try
                {
                    var workbook = new Aspose.Cells.Workbook(excelPath);
                    var worksheet = workbook.Worksheets[0];
                    var cells = worksheet.Cells;
                    int rowCount = cells.MaxDataRow;
                    int colCount = cells.MaxDataColumn;

                    // Find column indices by header name
                    int idxClientName = -1, idxInstanceType = -1, idxBuildVersion = -1, idxBuildVersionDate = -1, idxURL = -1;
                    for (int c = 0; c <= colCount; c++)
                    {
                        string header = cells[0, c].StringValue.Trim();
                        if (header.Equals("Client Name", StringComparison.OrdinalIgnoreCase)) idxClientName = c;
                        else if (header.Equals("Instance Type", StringComparison.OrdinalIgnoreCase)) idxInstanceType = c;
                        else if (header.Equals("Build Version", StringComparison.OrdinalIgnoreCase)) idxBuildVersion = c;
                        else if (header.Equals("Build Version Date", StringComparison.OrdinalIgnoreCase)) idxBuildVersionDate = c;
                        else if (header.Equals("URL", StringComparison.OrdinalIgnoreCase)) idxURL = c;
                    }
                    if (idxClientName == -1 || idxInstanceType == -1 || idxBuildVersion == -1 || idxBuildVersionDate == -1 || idxURL == -1)
                    {
                        MessageBox.Show($"Excel file missing required columns.\nFound: ClientName={idxClientName}, InstanceType={idxInstanceType}, BuildVersion={idxBuildVersion}, BuildVersionDate={idxBuildVersionDate}, URL={idxURL}");
                        return;
                    }

                    // Use the same file path as InstanceDataService (external location)
                    string dbPath = InstanceDataService.Instance.FilePath;
                    if (!System.IO.File.Exists(dbPath))
                    {
                        MessageBox.Show($"InstanceDB.xml not found at:\n{dbPath}");
                        return;
                    }

                    var xmlDoc = new System.Xml.XmlDocument();
                    xmlDoc.Load(dbPath);

                    int totalProcessed = 0;
                    int matchedCount = 0;
                    int updatedCount = 0;
                    StringBuilder logBuilder = new StringBuilder();

                    var instanceNodes = xmlDoc.GetElementsByTagName("Instance");

                    for (int r = 1; r <= rowCount; r++)
                    {
                        string clientName = cells[r, idxClientName].StringValue.Trim();
                        string instanceType = cells[r, idxInstanceType].StringValue.Trim();
                        string buildVersion = cells[r, idxBuildVersion].StringValue.Trim();
                        string buildVersionDate = cells[r, idxBuildVersionDate].StringValue.Trim();
                        string url = cells[r, idxURL].StringValue.Trim();

                        if (string.IsNullOrEmpty(clientName)) continue;
                        totalProcessed++;

                        // Find matching instance in XML by comparing BOTH strFullName AND InstanceType
                        System.Xml.XmlNode matchedInstance = null;
                        foreach (System.Xml.XmlNode instanceNode in instanceNodes)
                        {
                            var fullNameNode = instanceNode.SelectSingleNode("strFullName");
                            var instanceTypeNode = instanceNode.SelectSingleNode("InstanceType");

                            if (fullNameNode != null && instanceTypeNode != null)
                            {
                                string xmlName = Normalize(fullNameNode.InnerText);
                                string excelName = Normalize(clientName);
                                string xmlType = Normalize(instanceTypeNode.InnerText);
                                string excelType = Normalize(instanceType);

                                if (string.Equals(xmlName, excelName, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(xmlType, excelType, StringComparison.OrdinalIgnoreCase))
                                {
                                    matchedInstance = instanceNode;
                                    matchedCount++;
                                    break;
                                }
                            }
                        }

                        if (matchedInstance != null)
                        {
                            bool instanceChanged = false;
                            List<string> changes = new List<string>();

                            // Helper to update a field and track changes
                            Action<string, string> updateField = (field, newValue) =>
                            {
                                var node = matchedInstance.SelectSingleNode(field);
                                if (node != null)
                                {
                                    string oldValue = Normalize(node.InnerText);
                                    string normalizedNew = Normalize(newValue);
                                    if (!string.Equals(oldValue, normalizedNew, StringComparison.Ordinal))
                                    {
                                        node.InnerText = newValue;
                                        changes.Add($"{field}: '{oldValue}' → '{normalizedNew}'");
                                        instanceChanged = true;
                                    }
                                }
                            };

                            updateField("InstanceType", instanceType);
                            updateField("strBuildVersion", buildVersion);
                            updateField("strBuildReleaseDate", buildVersionDate);
                            updateField("strURL", url);

                            if (instanceChanged)
                            {
                                updatedCount++;
                                logBuilder.AppendLine($"✓ Updated '{clientName}' ({instanceType}): {string.Join(", ", changes)}");
                            }
                        }
                        else
                        {
                            logBuilder.AppendLine($"✗ No match found for: '{clientName}' ({instanceType})");
                        }
                    }

                    if (updatedCount > 0)
                    {
                        try
                        {
                            // Save with UTF-8 encoding to preserve formatting
                            System.Xml.XmlWriterSettings settings = new System.Xml.XmlWriterSettings
                            {
                                Indent = true,
                                IndentChars = "    ",
                                Encoding = new System.Text.UTF8Encoding(false),
                                OmitXmlDeclaration = false
                            };

                            using (System.Xml.XmlWriter writer = System.Xml.XmlWriter.Create(dbPath, settings))
                            {
                                xmlDoc.Save(writer);
                            }

                            // Verify the file was actually updated
                            System.IO.FileInfo fileInfo = new System.IO.FileInfo(dbPath);
                            DateTime saveTime = fileInfo.LastWriteTime;

                            MessageBox.Show($"Successfully updated {updatedCount} of {matchedCount} matched instances.\n\n" +
                                          $"File saved to:\n{dbPath}\n\n" +
                                          $"Last modified: {saveTime:yyyy-MM-dd HH:mm:ss}\n\n" +
                                          $"Details:\n{logBuilder.ToString()}",
                                "Update Complete", MessageBoxButton.OK, MessageBoxImage.Information);

                            // Optionally open the file location
                            //if (MessageBox.Show("Would you like to open the file location?", "Open File?",
                            //    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                            //{
                            //    Process.Start("explorer.exe", $"/select,\"{dbPath}\"");
                            //}
                        }
                        catch (System.UnauthorizedAccessException uae)
                        {
                            MessageBox.Show($"Permission denied when saving file:\n{dbPath}\n\nError: {uae.Message}\n\n" +
                                          "Try running the application as administrator or check file permissions.",
                                "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                        catch (System.IO.IOException ioe)
                        {
                            MessageBox.Show($"File I/O error when saving:\n{dbPath}\n\nError: {ioe.Message}\n\n" +
                                          "The file might be open in another application.",
                                "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }
                    else
                    {
                        MessageBox.Show($"No changes detected.\n\nProcessed: {totalProcessed} rows\nMatched: {matchedCount} instances\nUpdated: 0\n\n" +
                                      $"Checked file: {dbPath}\n\n{logBuilder.ToString()}",
                            "No Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error processing Excel:\n{ex.Message}\n\nStack trace:\n{ex.StackTrace}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

    }
}
