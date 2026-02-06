using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DatabaseExtractUtility
{
    static class CommonFunction
    {
        public static bool CheckSQLHasNoLock(string sql)
        {
            //sql = "SELECT * FROM MyTable WITH(NOLOCK) JOIN AnotherTable (NOLOCK) ON... INTO #TempTable FROM MySchema.MyTable JOIN YetAnotherTable OUTER APPLY OUTER_APPLY_TABLE OUTER APPLY (SELECT * FROM OUTER_APPLY_TABLEA_2 WITH(NOLOCK) ) NOLOCK ON...";
            bool IsValid = true;
            //string pattern = @"(?:FROM|JOIN|INTO)\s+(?:\w+\.)?(?<tableName>[\w]+)(?:\s*\((?:NOLOCK)\)|\s+WITH\s*\((?:NOLOCK)\)|\s+WITH\s*\((?:NOLOCK)\s*\))?";
            //string pattern = @"(?:FROM|JOIN|INTO)\s+(?:\w+\.)?(?<tableName>[\w]+)(?:\s+(?<alias>[\w]+)|(?:\s*\((?:NOLOCK)\)|\s+WITH\s*\((?:NOLOCK)\)|\s+WITH\s*\((?:NOLOCK)\s*\))?";
            string pattern = @"(?:FROM|JOIN|INTO)\s+(?:\w+\.)?(?<tableName>[\w]+)\s*(?<alias>[\w]*)?(?:\s*\((?:NOLOCK)\)|\s+WITH\s*\((?:NOLOCK)\)|\s+WITH\s*\((?:NOLOCK)\s*\))?";
            string patternNoLock = @"(WITH\s*\(\s*NOLOCK\s*\)|\s*\(\s*NOLOCK\s*\))";
            MatchCollection matches = Regex.Matches(sql, pattern, RegexOptions.IgnoreCase);
            List<string> tableNames = new List<string>();
            foreach (Match match in matches)
                tableNames.Add(match.Value);

            foreach (string table in tableNames)
            {
                MatchCollection matchesNoLock = Regex.Matches(table, patternNoLock, RegexOptions.IgnoreCase);
                if (matchesNoLock.Count <= 0) { IsValid = false; break; }
            }
            return IsValid;
        }     
    }
}
