using Microsoft.EntityFrameworkCore;
using SMT.Access.Data;
using SMT.Agents.DataAssistant.Sql;
using System;
using System.Collections.Generic;
using Xunit;

namespace SMT.Access.Test.Assistant
{
    // run_sql safety: the guard that every model-written query passes before it runs, and the
    // schema description the model writes SQL against. No database connection needed.
    public class AssistantSqlTests
    {
        private static readonly ISet<string> Tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Reports", "Employees", "MachineRepairs", "Machines", "Lines",
        };

        [Theory]
        [InlineData("SELECT TOP 5 Employee, COUNT(*) AS Repairs FROM Reports WHERE Status = 1 GROUP BY Employee ORDER BY Repairs DESC")]
        [InlineData("select e.FullName, count(*) from dbo.MachineRepairs r join Employees e on e.Id = r.EmployeeId group by e.FullName")]
        [InlineData("WITH r AS (SELECT LineId, COUNT(*) c FROM Reports GROUP BY LineId) SELECT l.Name, r.c FROM r JOIN Lines l ON l.Id = r.LineId")]
        [InlineData("SELECT Name FROM Lines WHERE Id IN (SELECT LineId FROM Reports)")]
        [InlineData("SELECT Name FROM Lines UNION SELECT Name FROM Machines")]
        public void AllowsReadOnlySelects(string sql)
        {
            Assert.Null(SqlQueryGuard.Validate(sql, Tables));
        }

        [Theory]
        [InlineData("DELETE FROM Reports")]
        [InlineData("UPDATE Lines SET Name = 'x'")]
        [InlineData("INSERT INTO Lines(Name) VALUES ('x')")]
        [InlineData("DROP TABLE Reports")]
        [InlineData("TRUNCATE TABLE Reports")]
        [InlineData("EXEC xp_cmdshell 'dir'")]
        [InlineData("SELECT * INTO NewTable FROM Reports")]
        [InlineData("SELECT 1; DELETE FROM Reports")]
        [InlineData("SELECT * FROM Reports\nGO\nSELECT * FROM Lines")]
        [InlineData("SELECT * FROM Vacations")]
        [InlineData("SELECT * FROM sys.tables")]
        [InlineData("SELECT * FROM INFORMATION_SCHEMA.COLUMNS")]
        [InlineData("SELECT * FROM smtIdentity.dbo.AspNetUsers")]
        [InlineData("SELECT * FROM otherserver.db.dbo.Lines")]
        [InlineData("SELECT * FROM OPENROWSET('SQLNCLI', 'Server=x;Trusted_Connection=yes;', 'SELECT 1')")]
        [InlineData("SELECT * FROM OPENQUERY(linked, 'SELECT 1')")]
        [InlineData("SELECT * FROM OPENDATASOURCE('SQLNCLI', 'Data Source=x').db.dbo.t")]
        [InlineData("SELECT * FROM fn_my_permissions(NULL, 'DATABASE')")]
        [InlineData("SELEC Name FROM Lines")]
        [InlineData("")]
        public void RejectsAnythingElse(string sql)
        {
            Assert.NotNull(SqlQueryGuard.Validate(sql, Tables));
        }

        [Fact]
        public void Schema_ListsRealTables_HidesPersonalData()
        {
            // The real SQL Server model (building it does not connect to the server).
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer("Server=unused;Database=unused", s => s.UseHierarchyId())
                .Options;
            using var context = new AppDbContext(options);

            var schema = DatabaseSchema.Build(context.Model);

            Assert.Contains("Reports", schema.Tables);
            Assert.Contains("MachineRepairs", schema.Tables);
            Assert.Contains("Employees(", schema.Text);
            Assert.Contains("FullName", schema.Text);
            Assert.Contains("-- one row per defect", schema.Text);
            // Enum columns are spelled out so the model can filter on them.
            Assert.Contains("1=Import", schema.Text);

            foreach (var hidden in DatabaseSchema.HiddenTables)
                Assert.DoesNotContain(hidden, schema.Tables);
            Assert.DoesNotContain("Vacations(", schema.Text);
            var employees = schema.Text.Substring(schema.Text.IndexOf("Employees(", StringComparison.Ordinal));
            employees = employees.Substring(0, employees.IndexOf('\n'));
            Assert.DoesNotContain("Phone", employees);
            Assert.DoesNotContain("Birthday", employees);
            Assert.DoesNotContain("Details", employees);
            Assert.DoesNotContain("PhoneNumber", schema.Text);
        }
    }
}
