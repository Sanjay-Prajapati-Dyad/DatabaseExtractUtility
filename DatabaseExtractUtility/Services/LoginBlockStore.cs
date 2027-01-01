using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace DatabaseExtractUtility.Services
{
    /// <summary>
    /// Remembers ALIS credentials the server has rejected, so the same wrong password is not sent again and the
    /// account does not get locked. Stored as a LoginBlock sub-node of each affected Instance in the shared
    /// InstanceDB.xml so the block applies to everyone. The key includes the password, so saving a new password lifts the block by itself.
    /// </summary>
    public static class LoginBlockStore
    {
        private const string ElementName = "LoginBlock";

        // Fallback for this run when the shared file cannot be read or written
        private static readonly HashSet<string> _local = new HashSet<string>();

        public sealed class Block
        {
            public string Machine { get; set; }
            public string When { get; set; }
        }

        /// <summary>The block for this site + user + password, or null when a login may be attempted.</summary>
        public static Block Find(string filePath, string site, string user, string password)
        {
            string key = Key(site, user, password);
            try
            {
                var el = Load(filePath).Root.Elements("Instance").Elements(ElementName).FirstOrDefault(x =>
                    (string)x.Attribute("Key") == key &&
                    string.Equals((string)x.Attribute("Blocked"), "True", StringComparison.OrdinalIgnoreCase));
                if (el != null) return new Block { Machine = (string)el.Attribute("Machine"), When = (string)el.Attribute("When") };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[LoginBlockStore] Read failed: " + ex.Message);
            }
            return _local.Contains(key) ? new Block { Machine = Environment.MachineName, When = "" } : null;
        }

        /// <summary>
        /// Records a rejected login on every instance that uses this account.
        /// Returns false when it could only be kept on this computer.
        /// </summary>
        public static bool Add(string filePath, string site, string user, string password)
        {
            string key = Key(site, user, password);
            _local.Add(key);
            try
            {
                var doc = Load(filePath);
                var instances = AccountInstances(doc, site, user);
                if (instances.Count == 0) return false;

                foreach (var instance in instances)
                {
                    instance.Elements(ElementName).Remove();
                    instance.Add(new XElement(ElementName,
                        new XAttribute("Blocked", "True"),
                        new XAttribute("Machine", Environment.MachineName),
                        new XAttribute("When", DateTime.Now.ToString("yyyy-MM-dd HH:mm")),
                        new XAttribute("Key", key)));
                }
                Save(doc, filePath);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[LoginBlockStore] Write failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// After a successful login: drops the account's blocks that no longer apply (the instance now has a
        /// different password). An instance still holding the rejected password keeps its block.
        /// </summary>
        public static void RemoveStale(string filePath, string site, string user)
        {
            try
            {
                var doc = Load(filePath);
                var stale = AccountInstances(doc, site, user)
                    .SelectMany(instance =>
                    {
                        string current = Key(site, user, Account(instance).CredentialPassword);
                        return instance.Elements(ElementName).Where(x => (string)x.Attribute("Key") != current);
                    })
                    .ToList();
                if (stale.Count == 0) return;

                foreach (var el in stale) el.Remove();
                Save(doc, filePath);
            }
            catch (Exception ex)
            {
                // Only housekeeping: the login itself has already worked
                System.Diagnostics.Debug.WriteLine("[LoginBlockStore] Cleanup failed: " + ex.Message);
            }
        }

        /// <summary>The credential fields of an instance element (including the legacy combined field).</summary>
        public static Instance Account(XElement instance) => new Instance
        {
            strCredentials        = (string)instance.Element("strCredentials"),
            strCredentialUser     = (string)instance.Element("strCredentialUser"),
            strCredentialPassword = (string)instance.Element("strCredentialPassword")
        };

        /// <summary>Instances whose ALIS URL and credential user are this account.</summary>
        private static List<XElement> AccountInstances(XDocument doc, string site, string user)
        {
            return doc.Root.Elements("Instance").Where(x =>
            {
                return Normalize(Account(x).CredentialUser) == Normalize(user)
                       && Normalize(Site((string)x.Element("strURL"))) == Normalize(site);
            }).ToList();
        }

        /// <summary>scheme://host[:port] of an ALIS URL, the same form the Login button uses.</summary>
        private static string Site(string url)
        {
            Uri uri;
            if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri)) return "";
            return uri.Scheme + "://" + uri.Host + (uri.IsDefaultPort ? "" : ":" + uri.Port);
        }

        private static XDocument Load(string filePath)
        {
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                return XDocument.Load(fs);
        }

        private static void Save(XDocument doc, string filePath)
        {
            InstanceDataService.BackupInstanceDb(filePath);
            doc.Save(filePath);
        }

        private static string Normalize(string s) => (s ?? "").Trim().ToLowerInvariant();

        private static string Key(string site, string user, string password)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(
                    Encoding.UTF8.GetBytes(Normalize(site) + "\n" + Normalize(user) + "\n" + (password ?? ""))));
        }
    }
}
