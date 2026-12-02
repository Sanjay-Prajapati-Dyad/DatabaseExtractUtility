using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using DatabaseExtractUtility.Services;

namespace DatabaseExtractUtility
{
    public partial class InstancesWindow : Window
    {
        private List<Instance> _all;

        public InstancesWindow()
        {
            InitializeComponent();
            Loaded += (s, e) => Load();
        }

        private void Load()
        {
            _all = InstanceDataService.Instance.GetInstances()
                   ?? new List<Instance>();

            int total = _all.Count;
            txtSubtitle.Text = total + " instance" + (total == 1 ? "" : "s") + " in InstanceDB";

            ApplyFilter();
            txtSearch.Focus();
        }

        private void TxtSearch_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            txtSearchPlaceholder.Visibility =
                string.IsNullOrEmpty(txtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilter();
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            txtSearch.Clear();
            txtSearch.Focus();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void ApplyFilter()
        {
            string raw = (txtSearch.Text ?? "").Trim();

            IEnumerable<Instance> result;

            if (string.IsNullOrEmpty(raw))
            {
                result = _all;
            }
            else
            {
                // Build a regex from the wildcard pattern:
                // * → .*    ? → .    everything else → escaped literal
                string pattern = "^" + string.Concat(raw.Select(c =>
                    c == '*' ? ".*" :
                    c == '?' ? "."  :
                    Regex.Escape(c.ToString()))) + "$";

                Regex rx;
                try
                {
                    rx = new Regex(pattern, RegexOptions.IgnoreCase);
                }
                catch
                {
                    // Fallback: treat as plain contains if the pattern is somehow invalid
                    rx = new Regex(Regex.Escape(raw), RegexOptions.IgnoreCase);
                }

                // If no wildcard chars, also allow plain substring match across all fields
                bool hasWildcard = raw.Contains('*') || raw.Contains('?');

                result = _all.Where(inst =>
                {
                    var fields = new[]
                    {
                        inst.strName           ?? "",
                        inst.strFullName       ?? "",
                        inst.strServer         ?? "",
                        inst.strDatabase       ?? "",
                        inst.strURL            ?? "",
                        inst.InstanceType      ?? "",
                        inst.strBuildVersion   ?? "",
                        inst.strIMName         ?? "",
                    };

                    if (hasWildcard)
                        return fields.Any(f => rx.IsMatch(f));

                    // No wildcard: substring match (case-insensitive)
                    return fields.Any(f =>
                        f.IndexOf(raw, StringComparison.OrdinalIgnoreCase) >= 0);
                });
            }

            var list = result.ToList();
            dgInstances.ItemsSource = list;

            int shown = list.Count;
            int total = _all.Count;
            txtStatus.Text = shown == total
                ? total + " instances"
                : shown + " of " + total + " shown";
        }
    }
}
