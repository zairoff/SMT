using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SMT.Access.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SMT.Agents.DataAssistant.Sql
{
    /// <summary>
    /// The database description the model writes SQL against, generated from the EF model so new
    /// tables and columns appear automatically after a migration. Hidden tables/columns (personal
    /// data) are left out here AND denied to the read-only login in the database.
    /// </summary>
    public class DatabaseSchema
    {
        // Keep in sync with deploy/sql/assistant-readonly-login.sql (the DENY statements).
        public static readonly string[] HiddenTables = { "Vacations", "EmployeeCareers", "EmployeeHistories" };

        public static readonly (string Table, string Column)[] HiddenColumns =
        {
            ("Employees", "Phone"),
            ("Employees", "Birthday"),
            ("Employees", "Details"),
            ("Employees", "ImagePath"),
            ("ServiceCenterRequestSenders", "Phone"),
            ("ServiceCenterRepairers", "PhoneNumber"),
        };

        // What the column names alone don't say. Short on purpose - every line is sent with each question.
        private static readonly Dictionary<string, string> TableNotes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Reports"] = "one row per defect found on a board at QC (the FTQ defect log). Status=1 means repaired/closed; then Employee is the NAME of the PCB repairer who repaired it (text, not an id), Action/Condition describe the repair and UpdatedDate is when it was repaired. CreatedDate is when the defect was found.",
            ["PcbReports"] = "defects found at a specific PCB component position (PcbPositions), recorded by an employee.",
            ["PcbRepairers"] = "which employees are PCB repairers.",
            ["MachineRepairs"] = "machine breakdowns/repairs: Issue, Action taken, EmployeeId = the machine repairer, Date. IsActive=1 only means a follow-up reminder (NotificationDate) was set.",
            ["MachineRepairers"] = "which employees are machine repairers.",
            ["Plans"] = "daily production plan per line and model: RequiredCount planned, ProducedCount produced.",
            ["HourlyPlans"] = "hourly production targets/results per line.",
            ["RepairAudits"] = "boards scanned for repair audit; Type 0=Audit, 1=Utilization (scrapped).",
            ["ReadyProductTransactions"] = "finished-goods warehouse movements; Status 1=Import (in), 2=Export (out), 3=Deleted.",
            ["Employees"] = "staff. FullName is the person's name. Some columns are access-restricted: always list columns explicitly and use COUNT(Id), never SELECT * or COUNT(*) on this table.",
            ["ServiceCenterRequestSenders"] = "access-restricted columns: list columns explicitly and use COUNT(Id), never SELECT * or COUNT(*).",
            ["ServiceCenterRepairers"] = "access-restricted columns: list columns explicitly and use COUNT(Id), never SELECT * or COUNT(*).",
            ["FeederScanLogs"] = "every reel/slot scan at the feeder operator station, with its result.",
            ["Components"] = "component catalog; PartNumber holds a JSON array of part numbers.",
        };

        private static readonly object Gate = new object();
        private static DatabaseSchema _instance;

        public string Text { get; private set; }

        public ISet<string> Tables { get; private set; }

        /// <summary>Built once from the first context (the EF model is the same for every instance).</summary>
        public static DatabaseSchema For(AppDbContext context)
        {
            lock (Gate)
            {
                return _instance ??= Build(context.Model);
            }
        }

        public static DatabaseSchema Build(IModel model)
        {
            var hiddenTables = new HashSet<string>(HiddenTables, StringComparer.OrdinalIgnoreCase);
            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var text = new StringBuilder();
            text.AppendLine("SQL Server database (T-SQL), all tables in schema dbo. Format: Table(Column type, ...) followed by foreign keys.");

            foreach (var entity in model.GetEntityTypes().Where(e => !e.IsOwned()).OrderBy(e => e.GetTableName()))
            {
                var table = entity.GetTableName();
                if (table == null || hiddenTables.Contains(table) || !tables.Add(table))
                    continue;

                var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
                var columns = entity.GetProperties()
                    .Where(p => !HiddenColumns.Any(h => h.Table.Equals(table, StringComparison.OrdinalIgnoreCase)
                                                    && h.Column.Equals(p.GetColumnName(store), StringComparison.OrdinalIgnoreCase)))
                    .Select(p => DescribeColumn(p, store));
                text.Append(table).Append('(').Append(string.Join(", ", columns)).AppendLine(")");

                foreach (var fk in entity.GetForeignKeys())
                {
                    var principal = fk.PrincipalEntityType.GetTableName();
                    if (principal == null || hiddenTables.Contains(principal))
                        continue;
                    text.Append("  ").Append(string.Join(",", fk.Properties.Select(p => p.GetColumnName(store))))
                        .Append(" -> ").Append(principal).Append('.').AppendLine(string.Join(",", fk.PrincipalKey.Properties.Select(p => p.Name)));
                }

                if (TableNotes.TryGetValue(table, out var note))
                    text.Append("  -- ").AppendLine(note);
            }

            return new DatabaseSchema { Text = text.ToString(), Tables = tables };
        }

        private static string DescribeColumn(IProperty property, StoreObjectIdentifier store)
        {
            var type = property.GetColumnType() ?? property.ClrType.Name;
            var description = $"{property.GetColumnName(store)} {type}";

            var clr = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            if (clr.IsEnum)
            {
                var values = Enum.GetValues(clr).Cast<object>().Select(v => $"{Convert.ToInt64(v)}={v}");
                description += " {" + string.Join(" ", values) + "}";
            }
            return description;
        }
    }
}
