using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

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

                if (strSQL.Contains("*") || strSQL.Contains("INSERT ")
                   || strSQL.Contains("UPDATE ") || strSQL.Contains("DELETE ")
                   || strSQL.Contains("TRUNCATE ") ||

                   //!(strSQL.Contains("SELECT") && strSQL.Contains("FROM") && strSQL.Contains("WHERE")) ||
                   !(strSQL.Contains("SELECT") && strSQL.Contains("FROM")) ||
                   !CommonFunction.CheckSQLHasNoLock(txtEditor.Text.ToUpper())
                   )
                {
                    MessageBox.Show("Please enter valid sql. Only select statement will work (with NOLOCK handeled)");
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
                objSend.TO = "s.prajapati@dyadtech.com";
                switch (Environment.MachineName)
                {
                    case "MRPPATEL":
                        objSend.CC = "mrp.patel@dyadtech.com";
                        break;
                    case "JSPATEL":
                        objSend.CC = "js.patel@dyadtech.com";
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
                objSend.TO = "s.prajapati@dyadtech.com";
                switch (Environment.MachineName)
                {
                    case "MRPPATEL":
                        objSend.CC = "mrp.patel@dyadtech.com";
                        break;
                    case "JSPATEL":
                        objSend.CC = "js.patel@dyadtech.com";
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

        private async void btnGetBuildDetails_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string strSQL = @"SELECT PivotTable.BUILDVERSION,PivotTable.BUILDVERSIONDATE,PivotTable.BaseUrl
                                FROM (
                                    SELECT setting_key, setting_value
                                    FROM adm_co_app_setting (nolock)
                                    WHERE setting_key IN ('BUILDVERSION', 'BUILDVERSIONDATE', 'BaseUrl')
                                ) AS SourceTable
                                PIVOT (
                                    MAX(setting_value)
                                    FOR setting_key IN ([BUILDVERSION], [BUILDVERSIONDATE], [BaseUrl])
                                ) AS PivotTable;";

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
                var tasks = new List<Task>();
                List<Instance> lstInstance = viewModel.Instances.Where(y => viewModel.SelectedALISv.ALISVersionName.ToLower() == y.alisVersion.ToString().ToLower() || viewModel.SelectedALISv.ALISVersionName == "All").OrderBy(x => !x.VpnRequired).ToList();
                foreach (Instance item in lstInstance)
                {                                                              
                    if (item.VpnRequired)
                    {
                        DataRow dr = ds.Tables["Summary"].NewRow();
                        dr["Client Name"] = item.strFullName;
                        dr["Instance Type"] = item.InstanceType;
                        dr["Build Version"] = item.InstanceType;
                        dr["Build Version Date"] = item.InstanceType;
                        dr["URL"] = item.InstanceType;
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

                                //DataTable dt1 = dt.Copy();
                                //dt1.TableName = item.strName;
                                //ds.Tables.Add(dt1);

                                DataRow dr = ds.Tables["Summary"].NewRow();
                                dr["Client Name"] = item.strFullName;
                                dr["Instance Type"] = item.InstanceType;
                                dr["Build Version"] = (dt != null && dt.Rows.Count > 0 ? dt.Rows[0]["BUILDVERSION"].ToString() : "");
                                dr["Build Version Date"] = (dt != null && dt.Rows.Count > 0 ? dt.Rows[0]["BUILDVERSIONDATE"].ToString() : "");
                                dr["URL"] = (dt != null && dt.Rows.Count > 0 ? dt.Rows[0]["BaseUrl"].ToString() : "");
                                ds.Tables["Summary"].Rows.Add(dr);
                            }
                        }
                        catch (Exception)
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
                objSend.TO = "s.prajapati@dyadtech.com";
                switch (Environment.MachineName)
                {
                    case "MRPPATEL":
                        objSend.CC = "mrp.patel@dyadtech.com";
                        break;
                    case "JSPATEL":
                        objSend.CC = "js.patel@dyadtech.com";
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
                    case "JRPATEL":
                        objSend.CC = "alisdb@dyadtech.com";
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
            string uri = "aliscwp:Alis%3d%2fgNS5e27CQldW%2bAuQWdwD2GIBzQcknYr0NRTSO%2be%2fvQ4hZ0jVQtne9m404zVXnJmAk%2fqS43rJ0ZxJoezPrDH9vzH4XZfqkmTWKHOF1Kt8zxa3kxThVTs1s0h%2bp75ROtxrlv10Sl18kJ6X%2fJF%2fI3xgJzf4DdKlGVPONY9S2C%2bWf%2f2DtnX7qnTmMDbaG%2f0yXDqICmqhWyRBXyXjEftuDC%2bx%2bMEJcXm4fDYtIaxaMj3yOZArpezcId9V8gyT5pPiTBgFVYzTjjJHl6Wu1pASUqf22eRwwx86vWelj2f6Ivod22uhYrEYI8%2fWVhDyh%2fFSDK64CwCZDdKUOWkwieH%2fiqRZs9phiFKFz%2fR92Jsc8NKTBAp6wBg4ejR2V7bLLWfPIIsD5N3DfjTQsGpQhoISLvAHimXFn232eny0XwEj5QiUge1piFvO7rlwX3ViVyF0IQ5cLZ3vvSkz%2fBfEFv40Xs99aViplXUX6nEduyBp9Z7t6WGrDeepkZ4X3nmbFnqneUpxQ%2fP2xKhu8FXT2MasW3%2bscG6S7HK1HXgF%2b%2f6TiahXowBOwkMHIx2VsfnXFixHfMt5icTFTakzDsS1FWpJcCSxpEqdWhm9dR5X6ukrw1Z1cUw4h2N20FoGGsl0HlPI0%2bcz35jVtkf2MLzf5XGoCk6161yVpwK2GnoVvD%2bif%2fwd0U%3d";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); 
        }

        private void btnTIEQR_Click(object sender, RoutedEventArgs e)
        {
            string uri = "aliscwp:Alis%3dyZWHlnH5H%2fiCWsZSGDGK5LWMmtRG7vOQGvB7fSOWx9%2fOdB6Y3DdOGsXnLszEkuViRpHwZCDjDq19sAjSCysPpvdK5h8V4ToLpIR0QWqUSIGHWMaI1XeXZSyFrpGQfT3mB%2bmRd5DyZdjWDlqUr%2fRXFdMxToZMWTdh7c3AON13b2AKcqe9IcNoOVFQY%2bVmb%2fWwsvIsuLJECo24T2Wwp73r%2f4XWziOlYguvhD4KgZ3Uj3tnRdpeFXtoX%2bNPArBTnG0YwzGJeDo7tg8LBCri1jgM2kWvpDSUit7warU2%2bcYFw6sPKNnRoejyebLrT97cvO0%2b%2fgIWJo9wIy5RpWtlQFFEcU2I37%2f84iBIzSQdrk0f%2bB2LLRbU4PmMqHexLQH%2f12wUz7JZV60nD7LyHQVA85kQeBcnhpR1GwdIajsXFcFPtWKPM%2fjBsaqvoIj%2fmeFjZA%2buycpzkHd2yIzeJJInUnpfMk8iNz%2fI%2bwp99cM%2f2EYBo%2bprjrHq%2f6GCpToiSQWIeOfYE%2blFpAK4ArdjBaOZcR3N88VQ1Yp6PmaCvxZY%2bqVjCdD9xjDmFpLauRlYeLoMqUDNrWMs7iEUMVKhdBw72s02fi4drUfjDHhh6xXt8eEwzJUWTdknoKSDrDa%2fV5KY94P5";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });

        }

        private void btnWHGQR_Click(object sender, RoutedEventArgs e)
        {
            string uri = "aliscwp:Alis%3dyZWHlnH5H%2fiCWsZSGDGK5LWMmtRG7vOQGvB7fSOWx99RVi4AyvtBOjYDFjmvt366rhfdKa2fyoOwWykSbJktzxNAwTKIQjQz1cSu5Dyr72RRJWvmWBAQzDodRL2lclIUk9ofdA2EZYrm9gHdYkVYux3YfjnzU1Ozv2WlybgOY4J7xAFRngfMOFK%2fhQcN6qjJyb6KFF1GplSjL02rXJsg4Jhkw%2bFjglvbUp%2fwPxdw11vQ9qJ66ixiL2v4l%2btVofx4tSpRyC4U29Ne%2b5kQlLNGRyucqRjPyOWNWEOx9HF2RcZyXAp0OYTDgFWWQ034ug7ViQ4aqM%2bappS73fFudstd68DuRCDaX3vcaJ4SMULqYoIyTnt0yxpvWVzZiwgVGi0v4N1vwlRdlJuenDHTUO9zL%2fqzae78%2b0mgedbG3RC4UaQBohQ%2bJaTSM4j%2fVKtMO2gRujOj9ms%2fuItnTr6zSFB4eUAgDCNOWOkqQSgrhN4WtJmQJlJRx7Xi40xx%2fNUnTB02h%2bekholyJcchl1ABvNdTC95UvkT5%2bK3rMzHDt4fhswP%2fiJbGxWw2fwbLgTDOF8hVnphJMnVDvLETVeAx1aUNY5mJM%2fjJxWaut0nTriHyaL0NIszDwPp%2bfFiZzElHT1OmBESPF73Jj98YXP2lTIsbgQ%3d%3d";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }

        private void btnWestcapQR_Click(object sender, RoutedEventArgs e)
        {
            string uri = "aliscwp:Alis%3dQT4%2bLAveSFj8XvDiLHOo%2fnHu8pf3xlSUJwW34WsosGfMkOtKUDF5Rwh5cZlarZHpLHrv0ZlPBhWdwLT5WXmyXwg1xh0AVrYZbwteO57FWWWgokwCG5wU2R6BhXDM0ecsaOkHDQAzly9fkff4Ia%2fhQ3%2f2NRV0lsXZA%2fB5YiRCKzuIs87tHcSniF%2fYK1d7gszzJhIBOq1Df60dFErTfvvVlVRWfQ02CBjShSrBQzkpcDVXvFpcYqpVdslB76ImWbMlQGW%2bGJSpbOTNm9IAVMYPmeaQOPaSWz2nHnD%2bHVLwDOQeWN%2bySdS6sU9Tqxvt0Q6m5jpI8jtntCrXnzm96gKK2M1u4rJNclL0pWN6Tp4EE1Wvma7vdOs%2bID0yoV%2bdEzBaH5KCUHBTdF2wDs%2bx%2buoupiPXk4DO6AAo%2f29Td8r4fyM%2bwpLND8m7jlRm2NGQ2uuadhBwaF36jvPJq%2b%2bOqwHugTj9nbIA2rad5%2fo%2b%2bz%2bhBIccxh8UVT5TVzo5ahj%2f52msllUbmL52%2fHg3Y34d6beUlZoNj8gzC7kaQzxzs%2bizrnQIKLlr%2f67DngoIxtcYAbNVUEeawAe%2fGr9ShDJiJ6dXB9DVeNpcRjH6rh8J%2bx8xbHgzjWciwpoymSKPJNYMVJZjf49bpAKtWO%2bqIKIFqO0qiQ%3d%3d";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
    }
}
