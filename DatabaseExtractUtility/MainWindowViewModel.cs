using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using DatabaseExtractUtility.Services;

namespace DatabaseExtractUtility
{

    public class Instance
    {
        public string Id { get; set; }
        public bool flg_active { get; set; }
        // Soft delete: 1 = deleted (kept in the XML, hidden everywhere in the app)
        public bool is_delete { get; set; }
        public string strName { get; set; }
        public string strFullName { get; set; }
        public string strServer { get; set; }
        public string strDatabase { get; set; }
        public string strUserId { get; set; }
        public string strPassword { get; set; }
        public bool VpnRequired { get; set; }
        public string InstanceType { get; set; }
        public ALISVersion alisVersion { get; set; }
        public string FullNameWithInstanceType
        {
            get { return $"{strFullName} - {InstanceType}"; }
        }

        public string strURL { get; set; }
        public string strIMName { get; set; }

        // Legacy combined field — kept for backward compat when reading old XML files; never written
        public string strCredentials { get; set; }

        // Separate credential fields (new format in XML)
        public string strCredentialUser { get; set; }
        public string strCredentialPassword { get; set; }

        public string strBuildVersion { get; set; }
        public string strBuildReleaseDate { get; set; }

        // Computed helpers — prefer new fields, fall back to parsing legacy strCredentials
        public string CredentialUser
        {
            get
            {
                if (!string.IsNullOrEmpty(strCredentialUser)) return strCredentialUser;
                if (string.IsNullOrEmpty(strCredentials)) return "";
                int idx = strCredentials.IndexOf('/');
                return idx >= 0 ? strCredentials.Substring(0, idx) : strCredentials;
            }
        }

        public string CredentialPassword
        {
            get
            {
                if (!string.IsNullOrEmpty(strCredentialPassword)) return strCredentialPassword;
                if (string.IsNullOrEmpty(strCredentials)) return "";
                int idx = strCredentials.IndexOf('/');
                return idx >= 0 ? strCredentials.Substring(idx + 1) : "";
            }
        }

        public override string ToString()
        {
            return strFullName ?? "";
        }
    }

    public class TableType
    {
        public string strCode { get; set; }
        public string strName { get; set; }
    }

    public enum ALISVersion
    {
        Emerald,
        Sapphire,
        DX
    }

    public class ALISV
    {
        public string ALISVersionName { get; set; }
    }


    public class MainWindowViewModel : INotifyPropertyChanged
    {
        private ObservableCollection<ALISV> _alisV;
        private ObservableCollection<Instance> _instances;
        private ObservableCollection<Instance> _AllInstances;
        private ObservableCollection<TableType> _tableTypes;
        private ALISV _selectedAlisv;
        private Instance _selectedInstance;
        private TableType _selectedTable;
        private bool _isLoading;
        private bool _isExcludeUAT;
        private bool _HasRights;
        private bool _CredentialHasRights;
        private bool _IsUpgradeProject;
        private bool _CanAddInstance;
        private bool _CanLogin;
        private string _ALISUpgradeURL;
        private string _instanceFilterText = "";
        private ListCollectionView _instancesView;
        private bool _syncingVersion = false;

        public MainWindowViewModel()
        {
            this.PropertyChanged += MainWindowViewModel_PropertyChanged;

            // Subscribe to InstanceDataService events for auto-reload
            var instanceService = InstanceDataService.Instance;
            instanceService.InstancesReloaded += OnInstancesReloaded;
            instanceService.LoadError += OnInstancesLoadError;

            BindALISv();
            BindInstances();
            BindTableTypes();
            //Instances = new ObservableCollection<Instance>();
            //TableTypes = new ObservableCollection<TableType>();
            SelectedTable = TableTypes.Where(x => x.strCode == "xddl").FirstOrDefault();
            //SelectedInstance = Instances.Where(x => x.strName == "Development").FirstOrDefault();
            //IsLoading = true;
            IsExcludeUAT = true;
            HasRights =
                Environment.MachineName == "SPRAJAPATI" || Environment.MachineName == "MRPPATEL" || Environment.MachineName == "RBHUVA"
                 || Environment.MachineName == "BSHINGALA" || Environment.MachineName == "KCHODVADIYA" || Environment.MachineName == "SBHAVNANI"
                 || Environment.MachineName == "NSADHU" || Environment.MachineName == "BBPRAJAPATI"
                 || Environment.MachineName == "DFALDU" || Environment.MachineName == "HPVADHER-LT" || Environment.MachineName == "AMAKADIA";

            CredentialHasRights = Environment.MachineName == "SPRAJAPATI" || Environment.MachineName == "MRPPATEL" || Environment.MachineName == "RBHUVA"
                 || Environment.MachineName == "BSHINGALA" || Environment.MachineName == "KCHODVADIYA" || Environment.MachineName == "SBHAVNANI"
                 || Environment.MachineName == "NSADHU" || Environment.MachineName == "BBPRAJAPATI"

                 || Environment.MachineName == "VMPARMAR" || Environment.MachineName == "SSURYAWANSHI" || Environment.MachineName == "CTHAKKAR"
                 || Environment.MachineName == "PDHOKIYA" || Environment.MachineName == "HMODI" || Environment.MachineName == "DRAJ"

                 || Environment.MachineName == "HPVADHER-LT";


            CanAddInstance = Environment.MachineName == "SPRAJAPATI" || Environment.MachineName == "BBPRAJAPATI";
        }

        private void MainWindowViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            try
            {
                switch (e.PropertyName)
                {
                    case "SelectedALISv":
                        {
                            if (_selectedAlisv != null)
                            {
                                IsUpgradeProject = (_selectedAlisv.ALISVersionName.ToLower() == "dx");
                                RebuildInstances();
                                // Only auto-select the first item when the user changed the
                                // version manually; skip it when we're syncing from an instance pick
                                if (!_syncingVersion)
                                {
                                    _syncingVersion = true;
                                    SelectedInstance = _instancesView != null ? _instancesView.Cast<Instance>().FirstOrDefault() : null;
                                    _syncingVersion = false;
                                }
                            }
                        }
                        break;
                    case "SelectedInstance":
                        {
                            bool canLoginMachine = Environment.MachineName == "SPRAJAPATI" || Environment.MachineName == "BBPRAJAPATI";
                            CanLogin = canLoginMachine
                                && _selectedInstance != null
                                && !string.IsNullOrWhiteSpace(_selectedInstance.strURL);

                            // Sync the Version dropdown to match the newly selected instance
                            if (_selectedInstance != null && !_syncingVersion && ALISv != null)
                            {
                                string instVer = _selectedInstance.alisVersion.ToString(); // "Emerald", "Sapphire", "DX"
                                var match = ALISv.FirstOrDefault(v =>
                                    string.Equals(v.ALISVersionName, instVer, StringComparison.OrdinalIgnoreCase));
                                if (match != null && match != _selectedAlisv)
                                {
                                    _syncingVersion = true;
                                    SelectedALISv = match;
                                    _syncingVersion = false;
                                }
                            }
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
            }
        }

        public void GetALISUpgradeURL()
        {
            IsLoading = true;
            try
            {
                ALISUpgradeURL = "";
                if (SelectedALISv.ALISVersionName.ToLower() == "dx")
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

                    string _connALIS = "Data Source=" + SelectedInstance.strServer.Trim() +
                                             ";Initial Catalog=" + SelectedInstance.strDatabase.Trim() +
                                             ";User ID=" + SelectedInstance.strUserId.Trim() +
                                             ";Password=" + SelectedInstance.strPassword.Trim() +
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

                            if (dt.Rows.Count > 0 && dt.Rows[0]["BaseUrl"] != DBNull.Value)
                            {
                                ALISUpgradeURL = dt.Rows[0]["BaseUrl"].ToString();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        // If permission denied or any error, fallback to strURL
                        if (string.IsNullOrEmpty(ALISUpgradeURL) && SelectedInstance != null)
                        {
                            ALISUpgradeURL = SelectedInstance.strURL;
                        }
                    }

                    if (string.IsNullOrEmpty(ALISUpgradeURL) && SelectedInstance != null)
                    {
                        ALISUpgradeURL = SelectedInstance.strURL;
                    }

                    if (!string.IsNullOrEmpty(ALISUpgradeURL))
                    {
                        Process.Start(new ProcessStartInfo(ALISUpgradeURL) { UseShellExecute = true });
                    }

                    //ALISUpgradeURL
                }
                else if (SelectedALISv.ALISVersionName.ToLower() == "sapphire")
                {
                    if (string.IsNullOrEmpty(ALISUpgradeURL) && SelectedInstance != null)
                    {
                        ALISUpgradeURL = SelectedInstance.strURL;
                    }

                    if (!string.IsNullOrEmpty(ALISUpgradeURL))
                    {
                        Process.Start(new ProcessStartInfo(ALISUpgradeURL) { UseShellExecute = true });
                    }
                }
                else if (SelectedALISv.ALISVersionName.ToLower() == "emerald")
                {
                    if (string.IsNullOrEmpty(ALISUpgradeURL) && SelectedInstance != null)
                    {
                        ALISUpgradeURL = SelectedInstance.strURL;
                    }

                    if (!string.IsNullOrEmpty(ALISUpgradeURL))
                    {
                        Process.Start(new ProcessStartInfo(ALISUpgradeURL) { UseShellExecute = true });
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"URL not found: Please ask admin to add URL", "Reload Error",
                MessageBoxButton.OK, MessageBoxImage.Warning);
                this.IsLoading = false;
            }
            finally
            {
                this.IsLoading = false;
            }
        }

        private static string NaturalSortKey(string s) =>
            Regex.Replace(s ?? "", @"\d+", m => m.Value.PadLeft(10, '0'));

        /// <summary>Sorts instances by full name (natural order: "Dev 2" before "Dev 10"), then type.</summary>
        public static List<Instance> SortByFullName(IEnumerable<Instance> source)
        {
            return source
                .OrderBy(i => NaturalSortKey(i.strFullName).ToLowerInvariant(), StringComparer.Ordinal)
                .ThenBy(i => i.InstanceType ?? "", StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Resolves an instance (possibly from a stale list) to the live object in AllInstances.
        /// Matches by Id first, then by full name + type + server + database.
        /// </summary>
        private Instance ResolveInstance(Instance inst)
        {
            if (inst == null || AllInstances == null) return null;
            if (AllInstances.Contains(inst)) return inst;

            Instance match = null;
            if (!string.IsNullOrEmpty(inst.Id))
                match = AllInstances.FirstOrDefault(i => i.Id == inst.Id);
            if (match == null)
                match = AllInstances.FirstOrDefault(i =>
                    i.strFullName == inst.strFullName &&
                    i.InstanceType == inst.InstanceType &&
                    i.strServer == inst.strServer &&
                    i.strDatabase == inst.strDatabase);
            return match;
        }

        /// <summary>
        /// Selects the given instance in the Database Connection dropdown, making sure the
        /// ALIS-version and text filters include it so the dropdown really shows it.
        /// </summary>
        public void SelectInstance(Instance inst)
        {
            Instance target = ResolveInstance(inst);
            if (target == null) return;

            _syncingVersion = true;
            try
            {
                string ver = target.alisVersion.ToString();
                if (_selectedAlisv == null ||
                    (!string.Equals(_selectedAlisv.ALISVersionName, "All", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(_selectedAlisv.ALISVersionName, ver, StringComparison.OrdinalIgnoreCase)))
                {
                    var match = ALISv != null
                        ? ALISv.FirstOrDefault(v => string.Equals(v.ALISVersionName, ver, StringComparison.OrdinalIgnoreCase))
                        : null;
                    if (match != null) SelectedALISv = match;
                }

                RebuildInstances();
                if (_instancesView != null && !_instancesView.Contains(target))
                {
                    InstanceFilterText = string.Empty;
                    RebuildInstances();
                }

                _selectedInstance = null; // force change notification even if the same object
                SelectedInstance = target;
            }
            finally
            {
                _syncingVersion = false;
            }
        }

        private class NaturalComparer : System.Collections.IComparer
        {
            public int Compare(object x, object y)
            {
                Instance a = x as Instance;
                Instance b = y as Instance;
                string ka = NaturalSortKey(a != null ? a.strFullName : "");
                string kb = NaturalSortKey(b != null ? b.strFullName : "");
                return string.Compare(ka, kb, StringComparison.Ordinal);
            }
        }

        /// <summary>Instance selected in Database Connection when nothing else is remembered.</summary>
        private const string DefaultInstanceId = "3e1f874b-9dd3-4748-9438-1566c07eb319";
        private const string DefaultInstanceFullName = "ALIS DX Dev";

        public Instance GetDefaultInstance()
        {
            if (_instancesView == null) return null;
            var all = _instancesView.Cast<Instance>().ToList();
            return all.FirstOrDefault(i => string.Equals(i.Id, DefaultInstanceId, StringComparison.OrdinalIgnoreCase))
                   ?? all.FirstOrDefault(i => string.Equals(i.strFullName, DefaultInstanceFullName, StringComparison.OrdinalIgnoreCase))
                   ?? all.FirstOrDefault();
        }

        private void RebuildInstances()
        {
            if (AllInstances == null) return;

            if (_instancesView == null || _instancesView.SourceCollection != AllInstances)
            {
                _instancesView = new ListCollectionView(AllInstances);
                _instancesView.CustomSort = new NaturalComparer();
                OnPropertyChanged("InstancesView");
            }

            string filter = (_instanceFilterText ?? "").Trim();
            string alisFilter = (_selectedAlisv != null && _selectedAlisv.ALISVersionName.ToLower() != "all")
                ? _selectedAlisv.ALISVersionName.ToLower()
                : null;

            if (string.IsNullOrEmpty(filter) && alisFilter == null)
            {
                _instancesView.Filter = null;
            }
            else
            {
                _instancesView.Filter = (obj) =>
                {
                    Instance inst = obj as Instance;
                    if (inst == null) return false;
                    if (alisFilter != null && inst.alisVersion.ToString().ToLower() != alisFilter) return false;
                    if (!string.IsNullOrEmpty(filter))
                    {
                        if ((inst.strFullName ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                            (inst.InstanceType ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                            return false;
                    }
                    return true;
                };
            }
        }

        private void BindALISv()
        {
            ALISv = new ObservableCollection<ALISV>();
            ALISv.Add(new ALISV() { ALISVersionName = "Emerald" });
            ALISv.Add(new ALISV() { ALISVersionName = "Sapphire" });
            ALISv.Add(new ALISV() { ALISVersionName = "DX" });
            ALISv.Add(new ALISV() { ALISVersionName = "All" });
            SelectedALISv = ALISv.Where(x => x.ALISVersionName == "DX").FirstOrDefault();
        }

        private void BindTableTypes()
        {
            TableTypes = new ObservableCollection<TableType>();
            TableTypes.Add(new TableType() { strCode = "xddl", strName = "XDDL Change Log" });
            //TableTypes.Add(new TableType() { strCode = "raterq", strName = "Rater Request" });
            //TableTypes.Add(new TableType() { strCode = "ivans", strName = "IVANS Request" });
        }

        private void BindInstances()
        {
            // Load instances from the InstanceDataService (external file with auto-reload)
            var instanceService = InstanceDataService.Instance;
            var loadedInstances = instanceService.GetInstances();

            AllInstances = new ObservableCollection<Instance>(loadedInstances);
            RebuildInstances();
            SelectedInstance = GetDefaultInstance();


            //////ALIS Plus Development
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "ALIS Upgrade Dev", strName = "ALIS Upgrade Development", strServer = "192.168.1.6", strDatabase = "ALISPlus_Dev_Blue", strUserId = "alisplus", strPassword = "XL3PA9iSo5es" });
            //////ALIS Plus Prod
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "ALIS Upgrade Prod", strName = "ALIS Upgrade Prod", strServer = "43.205.179.138", strDatabase = "ALIS_PROD_Blue", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus Novatae
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "Novater UAT - N", strName = "Novatae UAT - N", strServer = "13.58.3.181", strDatabase = "NOVATAE_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "Novater LIVE - N", strName = "Novatae LIVE - N", strServer = "3.19.82.54", strDatabase = "NOVATAE_UPGRADE_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus US Risk
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "US Risk UAT - N", strName = "US Risk UAT - N", strServer = "3.130.69.100", strDatabase = "USI_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "US Risk LIVE - N", strName = "US Risk LIVE - N", strServer = "3.130.69.100", strDatabase = "USI_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus JKRAR
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "JKrar UAT - N", strName = "JKrar UAT - N", strServer = "3.13.208.69", strDatabase = "JKRAR_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "JKrar LIVE - N", strName = "JKrar LIVE - N", strServer = "3.13.208.69", strDatabase = "JKRAR_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus AE
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "AE UAT - N", strName = "AE UAT - N", strServer = "3.128.161.189", strDatabase = "AE_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "AE LIVE - N", strName = "AE LIVE - N", strServer = "3.128.161.189", strDatabase = "AE_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus HM
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "HM UAT - N", strName = "HM UAT - N", strServer = "3.147.249.233", strDatabase = "HM_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "HM LIVE - N", strName = "HM LIVE - N", strServer = "3.147.249.233", strDatabase = "HM_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus Stormer
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "Stormer UAT - N", strName = "Stormer UAT - N", strServer = "3.13.97.152", strDatabase = "STR_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "Stormer LIVE - N", strName = "Stormer LIVE - N", strServer = "3.13.97.152", strDatabase = "STR_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus IIS
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "IIS UAT - N", strName = "IIS UAT - N", strServer = "3.147.249.233", strDatabase = "IIS_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "IIS LIVE - N", strName = "IIS LIVE - N", strServer = "3.147.249.233", strDatabase = "IIS_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus WDIS
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "WDIS UAT - N", strName = "WDIS UAT - N", strServer = "54.241.233.144", strDatabase = "WDIS_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "WDIS LIVE - N", strName = "WDIS LIVE - N", strServer = "54.241.233.144", strDatabase = "WDIS_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////ALIS Plus LANE
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "LANE UAT - N", strName = "LANE UAT - N", strServer = "3.19.145.81", strDatabase = "LANE_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Upgrade, VpnRequired = false, flg_active = true, strFullName = "LANE LIVE - N", strName = "LANE LIVE - N", strServer = "3.19.145.81", strDatabase = "LANE_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });


            ////////Development
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Development V2", strName = "Development", strServer = "192.168.1.6", strDatabase = "DEV_ALIS_II", strUserId = "login_alis_v2", strPassword = "Al2011v2" });
            ////////TEST
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Test V2", strName = "TEST_ALIS_V2", strServer = "192.168.1.6", strDatabase = "TEST_ALIS_V2", strUserId = "login_alis_v2", strPassword = "Al2011v2" });
            ////////PROD
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Production V2", strName = "PROD_ALIS_V2", strServer = "192.168.1.6", strDatabase = "PROD_ALIS_V2", strUserId = "login_alis_v2", strPassword = "Al2011v2" });
            //////////-DEMOW
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Sapphire, VpnRequired = false, flg_active = true, strFullName = "DMOW ALIS", strName = "DEMOW ALIS", strServer = "35.170.216.122", strDatabase = "DEMOW_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "DMOW NEW ALIS", strName = "DEMOW NEW ALIS", strServer = "35.170.216.122", strDatabase = "BC_DEMOW_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////////NSM
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "NSM UAT", strName = "NSM UAT", strServer = "40.114.35.78", strDatabase = "NSM_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "NSM LIVE (Query Report)", strName = "NSM LIVE", strServer = "40.114.35.78", strDatabase = "NSM_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////////B & R
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Brown & Riding NEW UAT", strName = "B&R NEW UAT", strServer = "13.56.24.98", strDatabase = "NEW_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Brown & Riding OLD UAT", strName = "B&R OLD UAT", strServer = "13.56.24.98", strDatabase = "UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Brown & Riding LIVE", strName = "B&R LIVE", strServer = "34.236.252.52", strDatabase = "LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });

            ////////NEC
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "NORTHEAST COVERAGES UAT", strName = "NEC UAT", strServer = "67.55.110.234", strDatabase = "UAT_ALIS_NEC", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "NORTHEAST COVERAGES LIVE", strName = "NEC LIVE", strServer = "67.55.110.234", strDatabase = "LIVE_ALIS_NEC", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });

            //////NECS
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "NEC Specialty UAT", strName = "NECS UAT", strServer = "34.233.154.64", strDatabase = "UAT_ALIS_NECSPECIALTY", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "NEC Specialty LIVE", strName = "NECS LIVE", strServer = "34.233.154.64", strDatabase = "LIVE_ALIS_NECSPECIALTY", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });

            ////////WWFI
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WWFI LA LIVE (VPN)", strName = "WWFI LA LIVE", strServer = "172.25.16.27", strDatabase = "LIVE_ALIS_WWFI", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WWFI RS LIVE (VPN)", strName = "WWFI RS LIVE", strServer = "172.24.16.168", strDatabase = "LIVE_ALIS_WWFI_SUB", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WWFI UAT (VPN)", strName = "WWFI UAT", strServer = "192.168.66.203", strDatabase = "UAT_ALIS_WWFI", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////////LSR
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "LSR UAT", strName = "LSR UAT", strServer = "3.130.93.179", strDatabase = "LSR_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "LSR LIVE", strName = "LSR LIVE", strServer = "3.130.93.179", strDatabase = "LSR_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////-WESTCAP

            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WESTCAP UAT (VPN)", strName = "WESTCAP UAT", strServer = "SQL-APPS-01-T", strDatabase = "WC_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WESTCAP LIVE (VPN) ALISUser", strName = "WESTCAP LIVE", strServer = "SQL-APPS-01", strDatabase = "WC_LIVE_ALIS", strUserId = "ALISUser", strPassword = "NsS0M1KZwog9W" }); //2 user and 2 password
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WESTCAP LIVE (VPN) ALISDev", strName = "WESTCAP LIVE", strServer = "SQL-APPS-01", strDatabase = "WC_LIVE_ALIS", strUserId = "ALISDev", strPassword = "ALISUser" }); //2 user and 2 password

            //////PEARLAND

            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "PEARLAND UAT", strName = "PNB UAT", strServer = "18.189.81.173", strDatabase = "PNB_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "PEARLAND LIVE", strName = "PNB LIVE", strServer = "18.189.81.173", strDatabase = "PNB_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////AUI
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "AUI UAT", strName = "AUI UAT", strServer = "209.200.48.213", strDatabase = "UAT_ALIS_AUI", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "AUI LIVE", strName = "AUI LIVE", strServer = "209.200.48.213", strDatabase = "LIVE_ALIS_AUI", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////AMYNTA
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "AMYNTA UAT", strName = "AMYNTA UAT", strServer = "35.170.40.169", strDatabase = "AMYNTA_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "AMYNTA LIVE", strName = "AMYNTA LIVE", strServer = "35.170.40.169", strDatabase = "AMYNTA_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////LMP
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Lake Murray Partners UAT", strName = "LMP UAT", strServer = "44.212.119.74", strDatabase = "LMP_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = false, flg_active = true, strFullName = "Lake Murray Partners LIVE", strName = "LMP LIVE", strServer = "44.212.119.74", strDatabase = "LMP_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////WHGREENE
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WHGREENE UAT (Query Report)", strName = "WHG UAT", strServer = "whg-alis-dev", strDatabase = "WHG_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "WHGREENE LIVE (Query Report)", strName = "WHG LIVE", strServer = "whg-alis-be", strDatabase = "WHG_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////-BROWNYARD
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "Brownyard UAT (VPN)", strName = "BY UAT", strServer = "10.0.1.220", strDatabase = "UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "Brownyard LIVE (VPN)", strName = "BY LIVE", strServer = "10.0.1.220", strDatabase = "LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });

            //////////TIE
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "TIE UAT (Query Report)", strName = "TIE UAT", strServer = "192.168.7.12", strDatabase = "UAT_ALIS_TIE", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "TIE LIVE (Query Report)", strName = "TIE LIVE", strServer = "192.168.7.12", strDatabase = "LIVE_ALIS_TIE", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            //////-CROUSE
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "CROUSE AND ASSOCIATES UAT (VPN)", strName = "C&A UAT", strServer = "dc02alisadb01", strDatabase = "CROUSE_UAT_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });
            ////Instances.Add(new Instance() { alisVersion = ALISVersion.Emerald, VpnRequired = true, flg_active = true, strFullName = "CROUSE AND ASSOCIATES LIVE (VPN)", strName = "C&A LIVE", strServer = "dc02alisadb01", strDatabase = "CROUSE_LIVE_ALIS", strUserId = "ieng_dev", strPassword = "4#,T%['c_]" });

            //string strFilePath = @"G:\Utilities Projects\Console\DatabaseExtractUtility\DatabaseExtractUtility\InstanceDB.xml";
            //SerializeToXmlFile(Instances, strFilePath);
            //TODO
            //Instances = Instances.OrderBy(x => x.strName).ToList();                              
        }

        public static void SerializeToXmlFile<T>(T obj, string filePath)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(T));
            using (StreamWriter writer = new StreamWriter(filePath))
            {
                serializer.Serialize(writer, obj);
            }
        }

        public static T DeserializeFromXmlFile<T>(string filePath)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(T));
            using (StreamReader reader = new StreamReader(filePath))
            {
                return (T)serializer.Deserialize(reader);
            }
        }


        public ObservableCollection<Instance> Instances
        {
            get { return _instances; }
            set
            {
                if (_instances != value)
                {
                    _instances = value;
                    OnPropertyChanged(nameof(Instances));
                }
            }
        }

        public ICollectionView InstancesView
        {
            get { return _instancesView; }
        }

        public ObservableCollection<ALISV> ALISv
        {
            get { return _alisV; }
            set
            {
                if (_alisV != value)
                {
                    _alisV = value;
                    OnPropertyChanged(nameof(ALISv));
                }
            }
        }


        public ObservableCollection<Instance> AllInstances
        {
            get { return _AllInstances; }
            set
            {
                if (_AllInstances != value)
                {
                    _AllInstances = value;
                    OnPropertyChanged(nameof(AllInstances));
                }
            }
        }

        public ObservableCollection<TableType> TableTypes
        {
            get { return _tableTypes; }
            set
            {
                if (_tableTypes != value)
                {
                    _tableTypes = value;
                    OnPropertyChanged(nameof(TableTypes));
                }
            }
        }

        public TableType SelectedTable
        {
            get { return _selectedTable; }
            set
            {
                if (_selectedTable != value)
                {
                    _selectedTable = value;
                    OnPropertyChanged(nameof(SelectedTable));
                }
            }
        }

        public Instance SelectedInstance
        {
            get { return _selectedInstance; }
            set
            {
                if (_selectedInstance != value)
                {
                    _selectedInstance = value;
                    OnPropertyChanged(nameof(SelectedInstance));
                }
            }
        }

        public ALISV SelectedALISv
        {
            get { return _selectedAlisv; }
            set
            {
                if (_selectedAlisv != value)
                {
                    _selectedAlisv = value;
                    OnPropertyChanged(nameof(SelectedALISv));
                }
            }
        }

        public bool IsLoading
        {
            get { return _isLoading; }
            set
            {
                if (_isLoading != value)
                {
                    _isLoading = value;
                    OnPropertyChanged(nameof(IsLoading));
                }
            }
        }

        public bool HasRights
        {
            get { return _HasRights; }
            set
            {
                if (_HasRights != value)
                {
                    _HasRights = value;
                    OnPropertyChanged(nameof(HasRights));
                }
            }
        }
        public bool CredentialHasRights
        {
            get { return _CredentialHasRights; }
            set
            {
                if (_CredentialHasRights != value)
                {
                    _CredentialHasRights = value;
                    OnPropertyChanged(nameof(CredentialHasRights));
                }
            }
        }
        
        public bool CanAddInstance
        {
            get { return _CanAddInstance; }
            set
            {
                if (_CanAddInstance != value)
                {
                    _CanAddInstance = value;
                    OnPropertyChanged(nameof(CanAddInstance));
                }
            }
        }

        public bool CanLogin
        {
            get { return _CanLogin; }
            set
            {
                if (_CanLogin != value)
                {
                    _CanLogin = value;
                    OnPropertyChanged(nameof(CanLogin));
                }
            }
        }

        public bool IsUpgradeProject
        {
            get { return _IsUpgradeProject; }
            set
            {
                if (_IsUpgradeProject != value)
                {
                    _IsUpgradeProject = value;
                    OnPropertyChanged(nameof(IsUpgradeProject));
                }
            }
        }

        public string ALISUpgradeURL
        {
            get { return _ALISUpgradeURL; }
            set
            {
                if (_ALISUpgradeURL != value)
                {
                    _ALISUpgradeURL = value;
                    OnPropertyChanged(nameof(ALISUpgradeURL));
                }
            }
        }

        public string InstanceFilterText
        {
            get { return _instanceFilterText; }
            set
            {
                if (_instanceFilterText != value)
                {
                    _instanceFilterText = value ?? "";
                    OnPropertyChanged(nameof(InstanceFilterText));
                    RebuildInstances();
                }
            }
        }

        public bool IsExcludeUAT
        {
            get { return _isExcludeUAT; }
            set
            {
                if (_isExcludeUAT != value)
                {
                    _isExcludeUAT = value;
                    OnPropertyChanged(nameof(IsExcludeUAT));
                }
            }
        }

        /// <summary>
        /// Event handler for when InstanceDB.xml is automatically reloaded
        /// </summary>
        private void OnInstancesReloaded(object sender, InstancesLoadedEventArgs e)
        {
            try
            {
                Debug.WriteLine($"[InstanceDataService] Reloaded {e.Count} instances at {e.LoadTime:HH:mm:ss}");

                // Reload the instances from the service
                var instanceService = InstanceDataService.Instance;
                var loadedInstances = instanceService.GetInstances();

                // Remember the currently selected instance to try to restore it
                var previousInstanceId   = SelectedInstance?.Id;
                var previousInstanceName = SelectedInstance?.strFullName;
                var previousInstanceType = SelectedInstance?.InstanceType;

                // Update AllInstances
                AllInstances = new ObservableCollection<Instance>(loadedInstances);

                // Reapply the ALIS version + text filter
                RebuildInstances();

                // Try to restore the previously selected instance
                if (!string.IsNullOrEmpty(previousInstanceName))
                {
                    var previousInstance = _instancesView != null
                        ? (_instancesView.Cast<Instance>().FirstOrDefault(i =>
                              !string.IsNullOrEmpty(previousInstanceId) && i.Id == previousInstanceId)
                           ?? _instancesView.Cast<Instance>().FirstOrDefault(i =>
                              i.strFullName == previousInstanceName &&
                              i.InstanceType == previousInstanceType))
                        : null;

                    if (previousInstance != null)
                    {
                        SelectedInstance = previousInstance;
                    }
                    else
                    {
                        SelectedInstance = _instancesView != null ? _instancesView.Cast<Instance>().FirstOrDefault() : null;
                    }
                }
                else
                {
                    SelectedInstance = _instancesView != null ? _instancesView.Cast<Instance>().FirstOrDefault() : null;
                }

                // Optional: Show a notification that data was reloaded
                // MessageBox.Show($"Instance data reloaded: {e.Count} instances", "Data Updated", 
                //     MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[InstanceDataService] Error handling reload: {ex.Message}");
                MessageBox.Show($"Error reloading instance data: {ex.Message}", "Reload Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Event handler for when there's an error loading InstanceDB.xml
        /// </summary>
        private void OnInstancesLoadError(object sender, InstancesLoadErrorEventArgs e)
        {
            Debug.WriteLine($"[InstanceDataService] Load error: {e.Exception.Message}");
            Debug.WriteLine($"[InstanceDataService] File path: {e.FilePath}");

            // Optional: Show error to user
            // MessageBox.Show($"Error loading instance data from:{Environment.NewLine}{e.FilePath}{Environment.NewLine}{Environment.NewLine}Error: {e.Exception.Message}", 
            //     "Instance Data Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }


        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // Move the methods from the MainWindow class to the MainWindowViewModel class
        // and modify them to use the properties in the MainWindowViewModel class
    }
}
