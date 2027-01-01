using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using DatabaseExtractUtility.Services;

namespace DatabaseExtractUtility
{
    public partial class InstanceFormControl : UserControl
    {
        public event EventHandler Saved;
        public event EventHandler Cancelled;

        /// <summary>Id of the instance written by the last Add/Edit save.</summary>
        public string LastSavedId { get; private set; }

        private bool   _editMode;
        private string _originalStrUrl;
        private string _originalId;
        private List<Instance> _copyInstances = new List<Instance>();

        public InstanceFormControl()
        {
            InitializeComponent();
        }

        // ── Public entry points ──────────────────────────────────────

        public void LoadForAdd(string defaultUserId = "", string defaultPwd = "")
        {
            _editMode = false;
            _originalStrUrl = null;
            _originalId = null;

            txtFormHeader.Text     = "Add New Instance";
            btnSaveInstance.Content = "➕  ADD TO InstanceDB";
            borderEmailSection.Visibility = Visibility.Visible;
            txtDividerLabel.Visibility    = Visibility.Collapsed;

            ResetFields();
            if (!string.IsNullOrEmpty(defaultUserId)) txtUserId.Text = defaultUserId;
            if (!string.IsNullOrEmpty(defaultPwd))
            {
                pwdPassword.Password  = defaultPwd;
                txtPasswordVisible.Text = defaultPwd;
            }

            PopulateCopyFromComboBox();
            HideCopyWarning();
        }

        public void LoadForEdit(Instance instance)
        {
            _editMode = true;
            _originalStrUrl = instance.strURL ?? "";
            _originalId     = instance.Id;

            txtFormHeader.Text     = "Edit Instance";
            btnSaveInstance.Content = "💾  SAVE CHANGES";
            borderEmailSection.Visibility = Visibility.Collapsed;
            txtDividerLabel.Visibility    = Visibility.Collapsed;

            txtStrName.Text     = instance.strName ?? "";
            txtStrFullName.Text = instance.strFullName ?? "";
            txtServer.Text      = instance.strServer ?? "";
            cboDatabase.Text    = instance.strDatabase ?? "";
            txtUserId.Text      = instance.strUserId ?? "";
            pwdPassword.Password  = instance.strPassword ?? "";
            txtPasswordVisible.Text = instance.strPassword ?? "";
            txtUrl.Text           = instance.strURL ?? "";
            txtBuildVersion.Text  = instance.strBuildVersion ?? "";
            txtImName.Text        = instance.strIMName ?? "";
            txtBuildReleaseDate.Text = instance.strBuildReleaseDate ?? "";

            txtCredentialUser.Text         = instance.CredentialUser;
            pwdCredentialPassword.Password = instance.CredentialPassword;
            txtCredentialPassword.Text     = instance.CredentialPassword;

            chkActive.IsChecked      = instance.flg_active;
            chkVpnRequired.IsChecked = instance.VpnRequired;

            switch (instance.alisVersion)
            {
                case ALISVersion.Sapphire: cboAlisVersion.SelectedIndex = 1; break;
                case ALISVersion.DX:       cboAlisVersion.SelectedIndex = 2; break;
                default:                   cboAlisVersion.SelectedIndex = 0; break;
            }

            string it = instance.InstanceType ?? "";
            if      (it.Equals("LIVE",     StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 1;
            else if (it.Equals("PRE-PROD", StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 2;
            else if (it.Equals("UAT",      StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 3;
            else if (it.Equals("DEV",      StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 4;
            else                                                                 cboInstanceType.SelectedIndex = 0;
        }

        // ── Database list ────────────────────────────────────────────

        // A different server means the loaded names no longer apply (the typed/selected name is kept)
        private void TxtServer_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (cboDatabase == null) return;
            string keep = cboDatabase.Text;
            cboDatabase.ItemsSource = null;
            cboDatabase.Text = keep;
        }

        private async void BtnLoadDatabases_Click(object sender, RoutedEventArgs e)
        {
            string server = txtServer.Text.Trim();
            string user   = txtUserId.Text.Trim();
            string pwd    = pwdPassword.Password.Trim();

            if (server.Length == 0) { MessageBox.Show("Enter the Server first.", "Load Databases", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (user.Length == 0 || pwd.Length == 0)
            {
                MessageBox.Show("Enter the User ID and Password first.", "Load Databases", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string conn = "Data Source=" + server + ";Initial Catalog=master;User ID=" + user +
                          ";Password=" + pwd + ";persist security info=False;Connect Timeout=10";

            btnLoadDatabases.IsEnabled = false;
            string keep = cboDatabase.Text;
            try
            {
                var names = await System.Threading.Tasks.Task.Run(() =>
                {
                    var list = new List<string>();
                    using (var c = new System.Data.SqlClient.SqlConnection(conn))
                    {
                        c.Open();
                        using (var cmd = new System.Data.SqlClient.SqlCommand(
                            "SELECT name FROM sys.databases WHERE database_id > 4 AND state_desc = 'ONLINE' " +
                            "AND HAS_DBACCESS(name) = 1 ORDER BY name", c))
                        {
                            cmd.CommandTimeout = 15;
                            using (var r = cmd.ExecuteReader())
                                while (r.Read()) list.Add(r.GetString(0));
                        }
                    }
                    return list;
                });

                cboDatabase.ItemsSource = names;
                cboDatabase.Text = keep;
                if (names.Count == 0)
                    MessageBox.Show("No user databases are accessible with this login.", "Load Databases",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    cboDatabase.IsDropDownOpen = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not load databases:\n" + ex.Message, "Load Databases",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btnLoadDatabases.IsEnabled = true;
            }
        }

        // ── Copy-from helpers ────────────────────────────────────────

        private void PopulateCopyFromComboBox()
        {
            _copyInstances.Clear();
            cboCopyFromInstance.Items.Clear();

            _copyInstances.Add(null);
            cboCopyFromInstance.Items.Add("— Select an instance —");

            var instances = MainWindowViewModel.SortByFullName(InstanceDataService.Instance.GetInstances());

            foreach (var inst in instances)
            {
                _copyInstances.Add(inst);
                cboCopyFromInstance.Items.Add(inst.FullNameWithInstanceType);
            }
            cboCopyFromInstance.SelectedIndex = 0;
        }

        private Instance GetSelectedCopyInstance()
        {
            int idx = cboCopyFromInstance.SelectedIndex;
            if (idx <= 0 || idx >= _copyInstances.Count) return null;
            return _copyInstances[idx];
        }

        private void ShowCopyWarning() { bdCopyWarning.Visibility = Visibility.Visible; }
        private void HideCopyWarning() { if (bdCopyWarning != null) bdCopyWarning.Visibility = Visibility.Collapsed; }

        private void CboCopyFromInstance_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            HideCopyWarning();
            if (cboCopyFromInstance.SelectedIndex <= 0) ResetFields();
        }

        private void CboCopyFromInstance_DropDownClosed(object sender, EventArgs e)
        {
            HideCopyWarning();
            if (cboCopyFromInstance.SelectedIndex <= 0) ResetFields();
        }

        private void ResetFields()
        {
            txtDividerLabel.Visibility = Visibility.Collapsed;
            txtStrName.Text     = "";
            txtStrFullName.Text = "";
            txtServer.Text      = "";
            cboDatabase.Text    = "";
            txtUserId.Text      = "ieng_dev";
            pwdPassword.Password  = "";
            txtPasswordVisible.Text = "";
            txtUrl.Text         = "";
            txtBuildVersion.Text  = "";
            txtBuildReleaseDate.Text = "";
            txtImName.Text      = "N/A";
            txtCredentialUser.Text         = "";
            pwdCredentialPassword.Password = "";
            txtCredentialPassword.Text     = "";
            chkVpnRequired.IsChecked = false;
            chkActive.IsChecked      = true;
            cboAlisVersion.SelectedIndex   = 2;
            cboInstanceType.SelectedIndex  = 0;
        }

        private void BtnCopyFromInstance_Click(object sender, RoutedEventArgs e)
        {
            var src = GetSelectedCopyInstance();
            if (src == null) { ShowCopyWarning(); return; }
            HideCopyWarning();

            txtServer.Text        = src.strServer ?? "";
            cboDatabase.Text      = src.strDatabase ?? "";
            txtUserId.Text        = src.strUserId ?? "";
            pwdPassword.Password  = src.strPassword ?? "";
            txtPasswordVisible.Text = src.strPassword ?? "";
            txtUrl.Text           = src.strURL ?? "";
            txtBuildVersion.Text  = src.strBuildVersion ?? "";
            txtBuildReleaseDate.Text = src.strBuildReleaseDate ?? "";
            txtImName.Text        = src.strIMName ?? "";
            chkVpnRequired.IsChecked = src.VpnRequired;
            chkActive.IsChecked      = src.flg_active;

            txtCredentialUser.Text          = src.CredentialUser;
            pwdCredentialPassword.Password  = src.CredentialPassword;
            txtCredentialPassword.Text      = src.CredentialPassword;

            switch (src.alisVersion)
            {
                case ALISVersion.Sapphire: cboAlisVersion.SelectedIndex = 1; break;
                case ALISVersion.DX:       cboAlisVersion.SelectedIndex = 2; break;
                default:                   cboAlisVersion.SelectedIndex = 0; break;
            }

            string it = src.InstanceType ?? "";
            if      (it.Equals("LIVE",     StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 1;
            else if (it.Equals("PRE-PROD", StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 2;
            else if (it.Equals("UAT",      StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 3;
            else if (it.Equals("DEV",      StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 4;
            else                                                                 cboInstanceType.SelectedIndex = 0;

            txtStrName.Text     = src.strName     ?? "";
            txtStrFullName.Text = src.strFullName ?? "";
            txtDividerLabel.Visibility = Visibility.Visible;
            txtStrName.Focus();
        }

        // ── Save ─────────────────────────────────────────────────────

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            if (_editMode) SaveEdit();
            else           SaveNew();
        }

        private void SaveNew()
        {
            try
            {
                string filePath = GetFilePath();
                if (filePath == null) return;

                XDocument doc;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    doc = XDocument.Load(fs);

                string newServer   = txtServer.Text.Trim();
                string newDatabase = cboDatabase.Text.Trim();
                string newUrl      = txtUrl.Text.Trim();

                var duplicate = doc.Root.Elements("Instance").FirstOrDefault(el =>
                {
                    if (InstanceDataService.IsDeleted(el)) return false;
                    bool sameServer   = string.Equals((string)el.Element("strServer"),   newServer,   StringComparison.OrdinalIgnoreCase);
                    bool sameDatabase = string.Equals((string)el.Element("strDatabase"), newDatabase, StringComparison.OrdinalIgnoreCase);
                    bool sameUrl      = !string.IsNullOrEmpty(newUrl)
                                     && !newUrl.Equals("N/A", StringComparison.OrdinalIgnoreCase)
                                     && string.Equals((string)el.Element("strURL"), newUrl, StringComparison.OrdinalIgnoreCase);
                    return sameServer && sameDatabase && sameUrl;
                });

                if (duplicate != null)
                {
                    string existingName = (string)duplicate.Element("strFullName") ?? (string)duplicate.Element("strName") ?? "unknown";
                    MessageBox.Show(
                        $"An instance with the same Server, Database and URL already exists:\n\n\"{existingName}\"\n\nPlease edit that instance instead.",
                        "Duplicate Instance", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                doc.Root.Add(BuildXElement());
                InstanceDataService.BackupInstanceDb(filePath);
                doc.Save(filePath);
                InstanceDataService.Instance.ReloadInstances();

                MessageBox.Show(
                    "Instance '" + txtStrName.Text.Trim() + "' added to InstanceDB.\n\nThe dropdown will refresh automatically.",
                    "Instance Added", MessageBoxButton.OK, MessageBoxImage.Information);

                Saved?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to save instance:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveEdit()
        {
            try
            {
                string filePath = GetFilePath();
                if (filePath == null) return;

                XDocument doc;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    doc = XDocument.Load(fs);

                var existing = !string.IsNullOrEmpty(_originalId)
                    ? doc.Root.Elements("Instance").FirstOrDefault(el => (string)el.Element("Id") == _originalId)
                    : null;

                if (existing == null)
                    existing = doc.Root.Elements("Instance")
                        .FirstOrDefault(el => (string)el.Element("strURL") == _originalStrUrl);

                if (existing == null)
                {
                    MessageBox.Show("Could not find instance to update.\nIt may have been deleted.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string newServer   = txtServer.Text.Trim();
                string newDatabase = cboDatabase.Text.Trim();
                string newUrl      = txtUrl.Text.Trim();

                var duplicate = doc.Root.Elements("Instance").FirstOrDefault(el =>
                {
                    if ((string)el.Element("Id") == _originalId) return false;
                    if (InstanceDataService.IsDeleted(el)) return false;
                    bool sameServer   = string.Equals((string)el.Element("strServer"),   newServer,   StringComparison.OrdinalIgnoreCase);
                    bool sameDatabase = string.Equals((string)el.Element("strDatabase"), newDatabase, StringComparison.OrdinalIgnoreCase);
                    bool sameUrl      = !string.IsNullOrEmpty(newUrl)
                                     && !newUrl.Equals("N/A", StringComparison.OrdinalIgnoreCase)
                                     && string.Equals((string)el.Element("strURL"), newUrl, StringComparison.OrdinalIgnoreCase);
                    return sameServer && sameDatabase && sameUrl;
                });

                if (duplicate != null)
                {
                    string existingName = (string)duplicate.Element("strFullName") ?? (string)duplicate.Element("strName") ?? "unknown";
                    MessageBox.Show(
                        $"Another instance with the same Server, Database and URL already exists:\n\n\"{existingName}\"",
                        "Duplicate Instance", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var updated = BuildXElement();
                // Keep a login block across edits, but drop it when a different password is being saved
                if (LoginBlockStore.Account(existing).CredentialPassword == LoginBlockStore.Account(updated).CredentialPassword)
                    updated.Add(existing.Elements("LoginBlock"));
                existing.ReplaceWith(updated);
                InstanceDataService.BackupInstanceDb(filePath);
                doc.Save(filePath);
                InstanceDataService.Instance.ReloadInstances();

                MessageBox.Show(
                    "Instance '" + txtStrName.Text.Trim() + "' updated successfully.\n\nThe dropdown will refresh automatically.",
                    "Instance Updated", MessageBoxButton.OK, MessageBoxImage.Information);

                Saved?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update instance:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            Cancelled?.Invoke(this, EventArgs.Empty);
        }

        // ── Fetch version ────────────────────────────────────────────

        private static readonly HttpClient _httpClient = CreateHttpClient();
        public  static HttpClient SharedHttpClient => _httpClient;

        private static HttpClient CreateHttpClient()
        {
            System.Net.ServicePointManager.SecurityProtocol =
                System.Net.SecurityProtocolType.Tls12 |
                System.Net.SecurityProtocolType.Tls11 |
                System.Net.SecurityProtocolType.Tls;
            return new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        }

        private async void BtnFetchVersion_Click(object sender, RoutedEventArgs e)
        {
            string rawUrl = txtUrl.Text.Trim();
            string baseUrl;
            try { baseUrl = new Uri(rawUrl).GetLeftPart(UriPartial.Authority); }
            catch { baseUrl = rawUrl.TrimEnd('/'); }

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                MessageBox.Show("Enter a URL first.", "No URL", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            btnFetchVersion.IsEnabled = false;
            btnFetchVersion.Content   = "...";
            try
            {
                string apiUrl = baseUrl + "/ALIS.Common/API/SystemParameters/GetBuildVersion";
                string json   = await _httpClient.GetStringAsync(apiUrl);
                var mVer  = Regex.Match(json, @"""build_version""\s*:\s*""([\d.]+)""");
                var mDate = Regex.Match(json, @"""build_version_dt""\s*:\s*""([^""]+)""");
                if (mVer.Success)
                {
                    txtBuildVersion.Text     = mVer.Groups[1].Value;
                    if (mDate.Success) txtBuildReleaseDate.Text = mDate.Groups[1].Value;
                }
                else
                    MessageBox.Show("API responded but 'build_version' key not found.\n\nRaw:\n" + json.Substring(0, Math.Min(300, json.Length)),
                        "Parse Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not fetch version.\n\nError:\n" + ex.Message,
                    "Fetch Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btnFetchVersion.IsEnabled = true;
                btnFetchVersion.Content   = "Fetch";
            }
        }

        // ── Validation & helpers ─────────────────────────────────────

        private bool Validate()
        {
            if (string.IsNullOrWhiteSpace(txtStrName.Text))      { MessageBox.Show("Name is required.");     return false; }
            if (string.IsNullOrWhiteSpace(txtServer.Text))       { MessageBox.Show("Server is required.");   return false; }
            if (string.IsNullOrWhiteSpace(cboDatabase.Text))     { MessageBox.Show("Database is required."); return false; }
            if (string.IsNullOrWhiteSpace(pwdPassword.Password)) { MessageBox.Show("Password is required."); return false; }
            return true;
        }

        private XElement BuildXElement()
        {
            string alisVer  = (cboAlisVersion.SelectedItem  as ComboBoxItem)?.Content?.ToString() ?? "DX";
            string instType = (cboInstanceType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "PROD";
            string id       = !string.IsNullOrEmpty(_originalId) ? _originalId : Guid.NewGuid().ToString();
            LastSavedId     = id;

            return new XElement("Instance",
                new XElement("Id",                 id),
                new XElement("flg_active",         chkActive.IsChecked == true ? "true" : "false"),
                new XElement("is_delete",          "0"),
                new XElement("strName",             txtStrName.Text.Trim()),
                new XElement("strFullName",         txtStrFullName.Text.Trim()),
                new XElement("strServer",           txtServer.Text.Trim()),
                new XElement("strDatabase",         cboDatabase.Text.Trim()),
                new XElement("strUserId",           txtUserId.Text.Trim()),
                new XElement("strPassword",         pwdPassword.Password.Trim()),
                new XElement("VpnRequired",         chkVpnRequired.IsChecked == true ? "true" : "false"),
                new XElement("alisVersion",         alisVer),
                new XElement("InstanceType",        instType),
                new XElement("strURL",              txtUrl.Text.Trim()),
                new XElement("strCredentialUser",     txtCredentialUser.Text.Trim()),
                new XElement("strCredentialPassword", pwdCredentialPassword.Password.Trim()),
                new XElement("strIMName",           txtImName.Text.Trim()),
                new XElement("strBuildVersion",     txtBuildVersion.Text.Trim()),
                new XElement("strBuildReleaseDate", txtBuildReleaseDate.Text.Trim())
            );
        }

        private string GetFilePath()
        {
            string filePath = ConfigurationManager.AppSettings["InstanceDbPath"];
            if (string.IsNullOrWhiteSpace(filePath))
                filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "InstanceDB.xml");
            filePath = System.Environment.ExpandEnvironmentVariables(filePath);
            if (!File.Exists(filePath))
            {
                MessageBox.Show("InstanceDB.xml not found at:\n" + filePath, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
            return filePath;
        }

    }
}
