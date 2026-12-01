using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SMT.Agents.DataAssistant.Sql
{
    /// <summary>
    /// Checks a model-written query before it runs: it must parse as T-SQL and be exactly one
    /// read-only SELECT over the allowed tables. This is the first line of defence; the second is
    /// the database login itself, which can only read (db_datareader) and is DENYed the personal
    /// columns/tables - so even a query that slips past this check cannot write or see them.
    /// </summary>
    public static class SqlQueryGuard
    {
        /// <summary>Returns null when the query may run, otherwise a reason the model can act on.</summary>
        public static string Validate(string sql, ISet<string> allowedTables)
        {
            if (string.IsNullOrWhiteSpace(sql))
                return "Query is empty.";
            if (sql.Length > 8000)
                return "Query is too long (max 8000 characters).";

            var parser = new TSql160Parser(initialQuotedIdentifiers: true);
            var fragment = parser.Parse(new StringReader(sql), out IList<ParseError> errors);
            if (errors.Count > 0)
                return "T-SQL syntax error: " + string.Join("; ", errors.Take(3).Select(e => $"line {e.Line}: {e.Message}"));

            var statements = ((TSqlScript)fragment).Batches.SelectMany(b => b.Statements).ToList();
            if (statements.Count != 1)
                return "Send exactly one SELECT statement (no GO, no multiple statements).";
            if (!(statements[0] is SelectStatement select))
                return "Only SELECT queries are allowed.";
            if (select.Into != null)
                return "SELECT ... INTO is not allowed.";

            // CTE names are declared at the top of the statement; collect them first so references
            // to them aren't mistaken for unknown tables (the visitor may reach them before the WITH).
            var cteNames = select.WithCtesAndXmlNamespaces?.CommonTableExpressions
                .Select(c => c.ExpressionName.Value) ?? Enumerable.Empty<string>();
            var visitor = new GuardVisitor(allowedTables, cteNames);
            select.Accept(visitor);
            return visitor.Error;
        }

        private class GuardVisitor : TSqlFragmentVisitor
        {
            private readonly ISet<string> _allowedTables;
            private readonly HashSet<string> _cteNames;

            public GuardVisitor(ISet<string> allowedTables, IEnumerable<string> cteNames)
            {
                _allowedTables = allowedTables;
                _cteNames = new HashSet<string>(cteNames, StringComparer.OrdinalIgnoreCase);
            }

            public string Error { get; private set; }

            private void Fail(string message)
            {
                if (Error == null)
                    Error = message;
            }

            public override void Visit(NamedTableReference node)
            {
                var name = node.SchemaObject;
                if (name.ServerIdentifier != null || name.DatabaseIdentifier != null)
                {
                    Fail("Only tables of this database are allowed (no database.schema.table names).");
                    return;
                }
                var schema = name.SchemaIdentifier?.Value;
                var table = name.BaseIdentifier.Value;
                if (schema == null && _cteNames.Contains(table))
                    return;
                if (schema != null && !schema.Equals("dbo", StringComparison.OrdinalIgnoreCase))
                {
                    Fail($"Schema '{schema}' is not allowed; use the dbo tables from the schema description.");
                    return;
                }
                if (!_allowedTables.Contains(table))
                    Fail($"Table '{table}' is not available. Use only the tables listed in the schema description.");
            }

            // Ways to reach other servers, files or arbitrary rowsets.
            public override void Visit(OpenRowsetTableReference node) => Fail("OPENROWSET is not allowed.");
            public override void Visit(BulkOpenRowset node) => Fail("OPENROWSET is not allowed.");
            public override void Visit(OpenQueryTableReference node) => Fail("OPENQUERY is not allowed.");
            public override void Visit(AdHocTableReference node) => Fail("OPENDATASOURCE is not allowed.");
            public override void Visit(OpenXmlTableReference node) => Fail("OPENXML is not allowed.");
            public override void Visit(SchemaObjectFunctionTableReference node) => Fail("Table-valued functions are not allowed.");
            public override void Visit(GlobalFunctionTableReference node) => Fail("Table-valued functions are not allowed.");
        }
    }
}
