using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;

namespace LedgerPro
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }

    internal static class Theme
    {
        public static readonly Color BgCanvas = Color.FromArgb(11, 14, 20);
        public static readonly Color BgSidebar = Color.FromArgb(15, 20, 29);
        public static readonly Color BgCard = Color.FromArgb(22, 28, 39);
        public static readonly Color BgInput = Color.FromArgb(30, 38, 52);
        public static readonly Color BgRowAlt = Color.FromArgb(18, 23, 33);
        public static readonly Color BgHover = Color.FromArgb(33, 42, 58);
        public static readonly Color Border = Color.FromArgb(42, 52, 70);
        public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);
        public static readonly Color Emerald = Color.FromArgb(16, 185, 129);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Sky = Color.FromArgb(56, 189, 248);
        public static readonly Color Crimson = Color.FromArgb(244, 63, 94);
    }

    public class LedgerModel
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string GroupName { get; set; } = "";
        public double OpeningBalance { get; set; }
        public string BalanceType { get; set; } = "Dr";
        public string Gstin { get; set; } = "";
    }

    public class ItemModel
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string Hsn { get; set; } = "";
        public string Unit { get; set; } = "PCS";
        public double GstRate { get; set; }
        public double SaleRate { get; set; }
        public double PurchaseRate { get; set; }
        public double StockQty { get; set; }
    }

    public class CartLine
    {
        public long ItemId { get; set; }
        public string Name { get; set; } = "";
        public string Hsn { get; set; } = "";
        public double Qty { get; set; }
        public double Rate { get; set; }
        public double GstRate { get; set; }
        public double Taxable { get; set; }
        public double GstAmt { get; set; }
        public double Total { get; set; }
    }

    public class AccountingDatabase
    {
        private readonly string _connString;

        public AccountingDatabase(string dbFile = "ledgerpro.db")
        {
            var fullPath = Path.Combine(AppContext.BaseDirectory, dbFile);
            _connString = $"Data Source={fullPath}";
            Initialize();
        }

        private SqliteConnection GetConn()
        {
            var conn = new SqliteConnection(_connString);
            conn.Open();
            return conn;
        }

        private void Initialize()
        {
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS ledgers (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT UNIQUE NOT NULL,
                    group_name TEXT NOT NULL,
                    opening_balance REAL DEFAULT 0.0,
                    balance_type TEXT DEFAULT 'Dr',
                    gstin TEXT DEFAULT ''
                );
                CREATE TABLE IF NOT EXISTS items (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT UNIQUE NOT NULL,
                    hsn TEXT DEFAULT '',
                    unit TEXT DEFAULT 'PCS',
                    gst_rate REAL DEFAULT 18.0,
                    sale_rate REAL DEFAULT 0.0,
                    purchase_rate REAL DEFAULT 0.0,
                    stock_qty REAL DEFAULT 0.0
                );
                CREATE TABLE IF NOT EXISTS vouchers (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    v_date TEXT NOT NULL,
                    v_type TEXT NOT NULL,
                    v_no TEXT NOT NULL,
                    party_ledger_id INTEGER,
                    narration TEXT DEFAULT '',
                    total_amount REAL DEFAULT 0.0
                );
                CREATE TABLE IF NOT EXISTS voucher_entries (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    voucher_id INTEGER NOT NULL,
                    ledger_id INTEGER NOT NULL,
                    dr_amount REAL DEFAULT 0.0,
                    cr_amount REAL DEFAULT 0.0
                );
                CREATE TABLE IF NOT EXISTS invoice_items (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    voucher_id INTEGER NOT NULL,
                    item_id INTEGER NOT NULL,
                    qty REAL NOT NULL,
                    rate REAL NOT NULL,
                    gst_rate REAL NOT NULL,
                    taxable_amt REAL NOT NULL,
                    gst_amt REAL NOT NULL,
                    total_amt REAL NOT NULL
                );";
            cmd.ExecuteNonQuery();

            var defaults = new[]
            {
                ("Cash", "Cash-in-Hand", "Dr"),
                ("Bank Account", "Bank Accounts", "Dr"),
                ("Sales Account", "Sales Accounts", "Cr"),
                ("Purchase Account", "Purchase Accounts", "Dr"),
                ("CGST", "Duties & Taxes", "Cr"),
                ("SGST", "Duties & Taxes", "Cr"),
                ("IGST", "Duties & Taxes", "Cr"),
                ("Capital Account", "Capital Account", "Cr")
            };

            foreach (var (name, grp, btype) in defaults)
            {
                using var ins = conn.CreateCommand();
                ins.CommandText = "INSERT OR IGNORE INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES ($n, $g, 0, $t, '')";
                ins.Parameters.AddWithValue("$n", name);
                ins.Parameters.AddWithValue("$g", grp);
                ins.Parameters.AddWithValue("$t", btype);
                ins.ExecuteNonQuery();
            }
        }

        public List<LedgerModel> GetLedgers()
        {
            var list = new List<LedgerModel>();
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, name, group_name, opening_balance, balance_type, gstin FROM ledgers ORDER BY name";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new LedgerModel
                {
                    Id = r.GetInt64(0),
                    Name = r.GetString(1),
                    GroupName = r.GetString(2),
                    OpeningBalance = r.GetDouble(3),
                    BalanceType = r.GetString(4),
                    Gstin = r.GetString(5)
                });
            }
            return list;
        }

        public long? GetLedgerId(string name)
        {
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id FROM ledgers WHERE name = $n";
            cmd.Parameters.AddWithValue("$n", name);
            var res = cmd.ExecuteScalar();
            return res == null ? null : Convert.ToInt64(res);
        }

        public void AddLedger(string name, string groupName, double openingBal, string bType, string gstin)
        {
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES ($n, $g, $b, $t, $gst)";
            cmd.Parameters.AddWithValue("$n", name.Trim());
            cmd.Parameters.AddWithValue("$g", groupName);
            cmd.Parameters.AddWithValue("$b", openingBal);
            cmd.Parameters.AddWithValue("$t", bType);
            cmd.Parameters.AddWithValue("$gst", gstin.Trim().ToUpperInvariant());
            cmd.ExecuteNonQuery();
        }

        public List<ItemModel> GetItems()
        {
            var list = new List<ItemModel>();
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, name, hsn, unit, gst_rate, sale_rate, purchase_rate, stock_qty FROM items ORDER BY name";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new ItemModel
                {
                    Id = r.GetInt64(0),
                    Name = r.GetString(1),
                    Hsn = r.GetString(2),
                    Unit = r.GetString(3),
                    GstRate = r.GetDouble(4),
                    SaleRate = r.GetDouble(5),
                    PurchaseRate = r.GetDouble(6),
                    StockQty = r.GetDouble(7)
                });
            }
            return list;
        }

        public void AddItem(string name, string hsn, string unit, double gst, double sRate, double pRate, double qty)
        {
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO items (name, hsn, unit, gst_rate, sale_rate, purchase_rate, stock_qty) VALUES ($n, $h, $u, $g, $sr, $pr, $q)";
            cmd.Parameters.AddWithValue("$n", name.Trim());
            cmd.Parameters.AddWithValue("$h", hsn.Trim());
            cmd.Parameters.AddWithValue("$u", unit.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$g", gst);
            cmd.Parameters.AddWithValue("$sr", sRate);
            cmd.Parameters.AddWithValue("$pr", pRate);
            cmd.Parameters.AddWithValue("$q", qty);
            cmd.ExecuteNonQuery();
        }

        private string NextVoucherNo(SqliteConnection conn, string vType)
        {
            var prefix = vType.Substring(0, Math.Min(3, vType.Length)).ToUpperInvariant();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM vouchers WHERE v_type = $t";
            cmd.Parameters.AddWithValue("$t", vType);
            long count = Convert.ToInt64(cmd.ExecuteScalar());
            return $"{prefix}-{count + 1:D4}";
        }

        public string PostSimpleVoucher(string vDate, string vType, long drId, long crId, double amount, string narration)
        {
            using var conn = GetConn();
            using var tx = conn.BeginTransaction();
            var vNo = NextVoucherNo(conn, vType);

            long vId;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO vouchers (v_date, v_type, v_no, party_ledger_id, narration, total_amount) VALUES ($d, $t, $no, $p, $nar, $amt); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("$d", vDate);
                cmd.Parameters.AddWithValue("$t", vType);
                cmd.Parameters.AddWithValue("$no", vNo);
                cmd.Parameters.AddWithValue("$p", drId);
                cmd.Parameters.AddWithValue("$nar", narration);
                cmd.Parameters.AddWithValue("$amt", amount);
                vId = Convert.ToInt64(cmd.ExecuteScalar());
            }

            InsertEntry(conn, tx, vId, drId, amount, 0);
            InsertEntry(conn, tx, vId, crId, 0, amount);
            tx.Commit();
            return vNo;
        }

        public (string vNo, double grandTotal) PostGstInvoice(string vDate, string vType, long partyId, string taxType, List<CartLine> lines, string narration)
        {
            using var conn = GetConn();
            using var tx = conn.BeginTransaction();
            var vNo = NextVoucherNo(conn, vType);

            double totalTaxable = Math.Round(lines.Sum(x => x.Taxable), 2);
            double totalGst = Math.Round(lines.Sum(x => x.GstAmt), 2);
            double grandTotal = Math.Round(totalTaxable + totalGst, 2);

            long vId;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO vouchers (v_date, v_type, v_no, party_ledger_id, narration, total_amount) VALUES ($d, $t, $no, $p, $nar, $amt); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("$d", vDate);
                cmd.Parameters.AddWithValue("$t", vType);
                cmd.Parameters.AddWithValue("$no", vNo);
                cmd.Parameters.AddWithValue("$p", partyId);
                cmd.Parameters.AddWithValue("$nar", narration);
                cmd.Parameters.AddWithValue("$amt", grandTotal);
                vId = Convert.ToInt64(cmd.ExecuteScalar());
            }

            foreach (var item in lines)
            {
                using var icmd = conn.CreateCommand();
                icmd.Transaction = tx;
                icmd.CommandText = "INSERT INTO invoice_items (voucher_id, item_id, qty, rate, gst_rate, taxable_amt, gst_amt, total_amt) VALUES ($v, $i, $q, $r, $g, $tx, $ga, $tot)";
                icmd.Parameters.AddWithValue("$v", vId);
                icmd.Parameters.AddWithValue("$i", item.ItemId);
                icmd.Parameters.AddWithValue("$q", item.Qty);
                icmd.Parameters.AddWithValue("$r", item.Rate);
                icmd.Parameters.AddWithValue("$g", item.GstRate);
                icmd.Parameters.AddWithValue("$tx", item.Taxable);
                icmd.Parameters.AddWithValue("$ga", item.GstAmt);
                icmd.Parameters.AddWithValue("$tot", item.Total);
                icmd.ExecuteNonQuery();

                using var ucmd = conn.CreateCommand();
                ucmd.Transaction = tx;
                ucmd.CommandText = vType == "Sales"
                    ? "UPDATE items SET stock_qty = stock_qty - $q WHERE id = $i"
                    : "UPDATE items SET stock_qty = stock_qty + $q WHERE id = $i";
                ucmd.Parameters.AddWithValue("$q", item.Qty);
                ucmd.Parameters.AddWithValue("$i", item.ItemId);
                ucmd.ExecuteNonQuery();
            }

            long salesId = GetLedgerIdInTx(conn, tx, "Sales Account");
            long purchaseId = GetLedgerIdInTx(conn, tx, "Purchase Account");
            long cgstId = GetLedgerIdInTx(conn, tx, "CGST");
            long sgstId = GetLedgerIdInTx(conn, tx, "SGST");
            long igstId = GetLedgerIdInTx(conn, tx, "IGST");

            if (vType == "Sales")
            {
                InsertEntry(conn, tx, vId, partyId, grandTotal, 0);
                InsertEntry(conn, tx, vId, salesId, 0, totalTaxable);
                if (totalGst > 0)
                {
                    if (taxType.Contains("Intra-State"))
                    {
                        double half = Math.Round(totalGst / 2.0, 2);
                        InsertEntry(conn, tx, vId, cgstId, 0, half);
                        InsertEntry(conn, tx, vId, sgstId, 0, Math.Round(totalGst - half, 2));
                    }
                    else InsertEntry(conn, tx, vId, igstId, 0, totalGst);
                }
            }
            else
            {
                InsertEntry(conn, tx, vId, purchaseId, totalTaxable, 0);
                if (totalGst > 0)
                {
                    if (taxType.Contains("Intra-State"))
                    {
                        double half = Math.Round(totalGst / 2.0, 2);
                        InsertEntry(conn, tx, vId, cgstId, half, 0);
                        InsertEntry(conn, tx, vId, sgstId, Math.Round(totalGst - half, 2), 0);
                    }
                    else InsertEntry(conn, tx, vId, igstId, totalGst, 0);
                }
                InsertEntry(conn, tx, vId, partyId, 0, grandTotal);
            }

            tx.Commit();
            return (vNo, grandTotal);
        }

        private long GetLedgerIdInTx(SqliteConnection conn, SqliteTransaction tx, string name)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT id FROM ledgers WHERE name = $n";
            cmd.Parameters.AddWithValue("$n", name);
            return Convert.ToInt64(cmd.ExecuteScalar());
        }

        private void InsertEntry(SqliteConnection conn, SqliteTransaction tx, long vId, long ledgerId, double dr, double cr)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES ($v, $l, $dr, $cr)";
            cmd.Parameters.AddWithValue("$v", vId);
            cmd.Parameters.AddWithValue("$l", ledgerId);
            cmd.Parameters.AddWithValue("$dr", dr);
            cmd.Parameters.AddWithValue("$cr", cr);
            cmd.ExecuteNonQuery();
        }

        public double GetLedgerNetBalance(long ledgerId)
        {
            var l = GetLedgers().First(x => x.Id == ledgerId);
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COALESCE(SUM(dr_amount),0), COALESCE(SUM(cr_amount),0) FROM voucher_entries WHERE ledger_id = $id";
            cmd.Parameters.AddWithValue("$id", ledgerId);
            using var r = cmd.ExecuteReader();
            r.Read();
            double dr = r.GetDouble(0) + (l.BalanceType == "Dr" ? l.OpeningBalance : 0);
            double cr = r.GetDouble(1) + (l.BalanceType == "Cr" ? l.OpeningBalance : 0);
            return dr - cr;
        }

        public (double sales, double purchases, double cashBank, double stockValue) GetDashboardMetrics()
        {
            using var conn = GetConn();
            using var c1 = conn.CreateCommand();
            c1.CommandText = "SELECT COALESCE(SUM(total_amount),0) FROM vouchers WHERE v_type='Sales'";
            double sales = Convert.ToDouble(c1.ExecuteScalar());

            using var c2 = conn.CreateCommand();
            c2.CommandText = "SELECT COALESCE(SUM(total_amount),0) FROM vouchers WHERE v_type='Purchase'";
            double purch = Convert.ToDouble(c2.ExecuteScalar());

            double cashBank = GetLedgers()
                .Where(l => l.GroupName == "Cash-in-Hand" || l.GroupName == "Bank Accounts")
                .Sum(l => GetLedgerNetBalance(l.Id));

            double stockVal = GetItems().Sum(i => Math.Max(0, i.StockQty) * i.PurchaseRate);
            return (sales, purch, cashBank, stockVal);
        }

        public DataTable GetDayBook(int limit = 200)
        {
            var dt = new DataTable();
            dt.Columns.AddRange(new[] { new DataColumn("Date"), new DataColumn("Voucher No"), new DataColumn("Type"), new DataColumn("Party"), new DataColumn("Amount (₹)"), new DataColumn("Narration") });
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"SELECT v.v_date, v.v_no, v.v_type, COALESCE(l.name, '-'), v.total_amount, v.narration
                                 FROM vouchers v LEFT JOIN ledgers l ON v.party_ledger_id = l.id ORDER BY v.id DESC LIMIT {limit}";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                dt.Rows.Add(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDouble(4).ToString("N2"), r.GetString(5));
            return dt;
        }

        public (DataTable table, double totDr, double totCr) GetTrialBalance()
        {
            var dt = new DataTable();
            dt.Columns.AddRange(new[] { new DataColumn("Ledger Name"), new DataColumn("Group"), new DataColumn("Debit (₹)"), new DataColumn("Credit (₹)") });
            double totDr = 0, totCr = 0;
            foreach (var l in GetLedgers())
            {
                double net = GetLedgerNetBalance(l.Id);
                if (Math.Abs(net) > 0.001)
                {
                    if (net > 0) { totDr += net; dt.Rows.Add(l.Name, l.GroupName, net.ToString("N2"), ""); }
                    else { totCr += -net; dt.Rows.Add(l.Name, l.GroupName, "", (-net).ToString("N2")); }
                }
            }
            return (dt, totDr, totCr);
        }

        public (DataTable table, double netProfit) GetProfitAndLoss()
        {
            var dt = new DataTable();
            dt.Columns.AddRange(new[] { new DataColumn("Section"), new DataColumn("Particulars"), new DataColumn("Amount (₹)") });
            double totalIncome = 0, totalExpense = 0;
            var incomeGroups = new HashSet<string> { "Sales Accounts", "Direct Incomes", "Indirect Incomes" };
            var expenseGroups = new HashSet<string> { "Purchase Accounts", "Direct Expenses", "Indirect Expenses" };

            foreach (var l in GetLedgers())
            {
                double net = GetLedgerNetBalance(l.Id);
                if (Math.Abs(net) < 0.001) continue;
                if (incomeGroups.Contains(l.GroupName))
                {
                    double amt = -net;
                    totalIncome += amt;
                    dt.Rows.Add("INCOME", $"{l.Name} ({l.GroupName})", amt.ToString("N2"));
                }
                else if (expenseGroups.Contains(l.GroupName))
                {
                    totalExpense += net;
                    dt.Rows.Add("EXPENSE", $"{l.Name} ({l.GroupName})", net.ToString("N2"));
                }
            }

            double netProfit = totalIncome - totalExpense;
            dt.Rows.Add("SUMMARY", "Total Income", totalIncome.ToString("N2"));
            dt.Rows.Add("SUMMARY", "Total Expense", totalExpense.ToString("N2"));
            dt.Rows.Add("RESULT", netProfit >= 0 ? "Net Profit" : "Net Loss", Math.Abs(netProfit).ToString("N2"));
            return (dt, netProfit);
        }

        public (DataTable table, double totalAssets, double totalLiabilities) GetBalanceSheet()
        {
            var dt = new DataTable();
            dt.Columns.AddRange(new[] { new DataColumn("Side"), new DataColumn("Account / Group"), new DataColumn("Amount (₹)") });
            var (_, netProfit) = GetProfitAndLoss();
            var plGroups = new HashSet<string> { "Sales Accounts", "Purchase Accounts", "Direct Expenses", "Indirect Expenses", "Direct Incomes", "Indirect Incomes" };
            double assets = 0, liabilities = 0;
            foreach (var l in GetLedgers())
            {
                if (plGroups.Contains(l.GroupName)) continue;
                double net = GetLedgerNetBalance(l.Id);
                if (Math.Abs(net) < 0.001) continue;
                if (net > 0)
                {
                    assets += net;
                    dt.Rows.Add("ASSET", $"{l.Name} [{l.GroupName}]", net.ToString("N2"));
                }
                else
                {
                    liabilities += -net;
                    dt.Rows.Add("LIABILITY / EQUITY", $"{l.Name} [{l.GroupName}]", (-net).ToString("N2"));
                }
            }
            if (netProfit >= 0)
            {
                liabilities += netProfit;
                dt.Rows.Add("LIABILITY / EQUITY", "Profit & Loss A/c (Net Profit)", netProfit.ToString("N2"));
            }
            else
            {
                assets += -netProfit;
                dt.Rows.Add("ASSET", "Profit & Loss A/c (Net Loss)", (-netProfit).ToString("N2"));
            }
            return (dt, assets, liabilities);
        }

        public (DataTable table, double closingBal) GetLedgerStatement(long ledgerId)
        {
            var dt = new DataTable();
            dt.Columns.AddRange(new[] { new DataColumn("Date"), new DataColumn("Voucher No"), new DataColumn("Type"), new DataColumn("Narration"), new DataColumn("Debit (₹)"), new DataColumn("Credit (₹)") });
            var l = GetLedgers().First(x => x.Id == ledgerId);
            double bal = l.BalanceType == "Dr" ? l.OpeningBalance : -l.OpeningBalance;
            dt.Rows.Add("-", "-", "Opening", "Opening Balance", bal >= 0 ? l.OpeningBalance.ToString("N2") : "", bal < 0 ? l.OpeningBalance.ToString("N2") : "");
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT v.v_date, v.v_no, v.v_type, v.narration, e.dr_amount, e.cr_amount
                                FROM voucher_entries e JOIN vouchers v ON e.voucher_id = v.id
                                WHERE e.ledger_id = $id ORDER BY v.v_date, v.id";
            cmd.Parameters.AddWithValue("$id", ledgerId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                double dr = r.GetDouble(4), cr = r.GetDouble(5);
                bal += dr - cr;
                dt.Rows.Add(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), dr > 0 ? dr.ToString("N2") : "", cr > 0 ? cr.ToString("N2") : "");
            }
            return (dt, bal);
        }
    }

    public class MainForm : Form
    {
        private readonly AccountingDatabase _db = new();
        private readonly List<CartLine> _cart = new();
        private List<LedgerModel> _ledgers = new();
        private List<ItemModel> _items = new();
        private readonly Dictionary<string, Panel> _pages = new();
        private readonly Dictionary<string, Button> _navButtons = new();
        private Panel _contentHost = null!;
        private Label _lblPageTitle = null!;
        private Label _lblStatus = null!;
        private Label _kpiSales = null!, _kpiPurch = null!, _kpiCash = null!, _kpiStock = null!;
        private DataGridView _dgvRecent = null!;
        private TextBox _txtLName = null!, _txtLBal = null!, _txtLGstin = null!;
        private ComboBox _cmbLGroup = null!, _cmbLBType = null!;
        private DataGridView _dgvLedgers = null!;
        private TextBox _txtIName = null!, _txtIHsn = null!, _txtIUnit = null!, _txtISRate = null!, _txtIPRate = null!, _txtIQty = null!;
        private ComboBox _cmbIGst = null!;
        private DataGridView _dgvItems = null!;
        private ComboBox _cmbBType = null!, _cmbBParty = null!, _cmbBTax = null!, _cmbBItem = null!;
        private TextBox _txtBDate = null!, _txtBQty = null!, _txtBRate = null!;
        private DataGridView _dgvCart = null!;
        private Label _lblTaxable = null!, _lblGstBreakup = null!, _lblBillTotal = null!;
        private ComboBox _cmbVType = null!, _cmbVDr = null!, _cmbVCr = null!;
        private TextBox _txtVDate = null!, _txtVAmt = null!, _txtVNarr = null!;
        private ComboBox _cmbRLedger = null!;
        private DataGridView _dgvReport = null!;
        private Label _lblReportFooter = null!;

        public MainForm()
        {
            Text = "LedgerPro — Accounting & GST Suite";
            Size = new Size(1320, 800);
            MinimumSize = new Size(1100, 680);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgCanvas;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            KeyPreview = true;
            BuildShell();
            BuildDashboardPage();
            BuildLedgersPage();
            BuildInventoryPage();
            BuildBillingPage();
            BuildVouchersPage();
            BuildReportsPage();
            RefreshAll();
            SwitchPage("Dashboard");
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F1: SwitchPage("Dashboard"); return true;
                case Keys.F2: SwitchPage("Ledgers"); return true;
                case Keys.F3: SwitchPage("Inventory"); return true;
                case Keys.F4: SwitchPage("Vouchers"); return true;
                case Keys.F8: _cmbBType.SelectedItem = "Sales"; SwitchPage("Billing"); return true;
                case Keys.F9: _cmbBType.SelectedItem = "Purchase"; SwitchPage("Billing"); return true;
                case Keys.F10: SwitchPage("Reports"); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void BuildShell()
        {
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 230, BackColor = Theme.BgSidebar, Padding = new Padding(12) };
            var brand = new Label { Text = "LEDGERPRO", Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Theme.Emerald, Location = new Point(14, 16), AutoSize = true };
            var sub = new Label { Text = "GST & ACCOUNTING ENGINE", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = Theme.TextMuted, Location = new Point(16, 46), AutoSize = true };
            sidebar.Controls.Add(brand);
            sidebar.Controls.Add(sub);
            var navItems = new[]
            {
                ("Dashboard", "F1   Dashboard"),
                ("Ledgers", "F2   Ledgers"),
                ("Inventory", "F3   Inventory"),
                ("Vouchers", "F4   Vouchers"),
                ("Billing", "F8   GST Billing"),
                ("Reports", "F10  Reports")
            };
            int y = 92;
            foreach (var (key, label) in navItems)
            {
                var btn = new Button
                {
                    Text = label, Location = new Point(10, y), Size = new Size(208, 42),
                    FlatStyle = FlatStyle.Flat, BackColor = Theme.BgSidebar, ForeColor = Theme.TextMuted,
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(12, 0, 0, 0), Cursor = Cursors.Hand
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = Theme.BgHover;
                string k = key;
                btn.Click += (_, _) => SwitchPage(k);
                sidebar.Controls.Add(btn);
                _navButtons[key] = btn;
                y += 48;
            }
            var shortcutHint = new Label
            {
                Text = "F8: Sales  •  F9: Purchase\nSQLite Local Engine",
                Dock = DockStyle.Bottom, Height = 46, ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 8.5f), TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 8)
            };
            sidebar.Controls.Add(shortcutHint);
            var topbar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Theme.BgSidebar, Padding = new Padding(20, 0, 20, 0) };
            var divider = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Border };
            topbar.Controls.Add(divider);
            _lblPageTitle = new Label { Text = "Dashboard", Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = Theme.TextPrimary, Location = new Point(22, 15), AutoSize = true };
            topbar.Controls.Add(_lblPageTitle);
            var quickSale = MakePrimaryButton("+ New GST Sale (F8)", Theme.Emerald, 175, 34);
            quickSale.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            quickSale.Location = new Point(880, 12);
            quickSale.Click += (_, _) => { _cmbBType.SelectedItem = "Sales"; SwitchPage("Billing"); };
            topbar.Controls.Add(quickSale);
            var statusBar = new Panel { Dock = DockStyle.Bottom, Height = 30, BackColor = Theme.BgSidebar };
            _lblStatus = new Label { Text = "Ready  •  ledgerpro.db", Dock = DockStyle.Fill, ForeColor = Theme.TextMuted, Font = new Font("Segoe UI", 8.5f), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 0, 0, 0) };
            statusBar.Controls.Add(_lblStatus);
            _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgCanvas, Padding = new Padding(20) };
            Controls.Add(_contentHost);
            Controls.Add(topbar);
            Controls.Add(statusBar);
            Controls.Add(sidebar);
        }

        private void SwitchPage(string key)
        {
            foreach (var kv in _pages) kv.Value.Visible = kv.Key == key;
            foreach (var kv in _navButtons)
            {
                bool active = kv.Key == key;
                kv.Value.BackColor = active ? Theme.BgCard : Theme.BgSidebar;
                kv.Value.ForeColor = active ? Theme.Emerald : Theme.TextMuted;
            }
            _lblPageTitle.Text = key == "Billing" ? "GST Billing (Sales & Purchase)" : key;
        }

        private Panel CreatePage(string key)
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgCanvas, Visible = false };
            _pages[key] = p;
            _contentHost.Controls.Add(p);
            return p;
        }

        private void BuildDashboardPage()
        {
            var page = CreatePage("Dashboard");
            var kpiRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 122, ColumnCount = 4, RowCount = 1, BackColor = Theme.BgCanvas };
            for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            _kpiSales = MakeKpiCard(kpiRow, 0, "TOTAL SALES", "₹0.00", Theme.Emerald);
            _kpiPurch = MakeKpiCard(kpiRow, 1, "TOTAL PURCHASES", "₹0.00", Theme.Amber);
            _kpiCash = MakeKpiCard(kpiRow, 2, "CASH & BANK", "₹0.00", Theme.Sky);
            _kpiStock = MakeKpiCard(kpiRow, 3, "STOCK VALUATION", "₹0.00", Theme.Crimson);
            var recentHeader = new Label { Text = "RECENT VOUCHERS & INVOICES", Dock = DockStyle.Top, Height = 40, ForeColor = Theme.TextMuted, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(4, 0, 0, 8) };
            _dgvRecent = MakeStyledGrid();
            page.Controls.Add(_dgvRecent);
            page.Controls.Add(recentHeader);
            page.Controls.Add(kpiRow);
        }

        private Label MakeKpiCard(TableLayoutPanel parent, int col, string title, string value, Color accent)
        {
            var card = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgCard, Margin = new Padding(6) };
            var strip = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = accent };
            var lblTitle = new Label { Text = title, Location = new Point(16, 18), AutoSize = true, ForeColor = Theme.TextMuted, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            var lblVal = new Label { Text = value, Location = new Point(14, 46), AutoSize = true, ForeColor = Theme.TextPrimary, Font = new Font("Segoe UI", 18, FontStyle.Bold) };
            card.Controls.AddRange(new Control[] { strip, lblTitle, lblVal });
            parent.Controls.Add(card, col, 0);
            return lblVal;
        }

        private void BuildLedgersPage()
        {
            var page = CreatePage("Ledgers");
            var card = new Panel { Dock = DockStyle.Top, Height = 122, BackColor = Theme.BgCard, Padding = new Padding(14) };
            card.Controls.Add(MakeFieldLabel("Ledger Name", 14, 14));
            _txtLName = MakeInput(14, 34, 230);
            card.Controls.Add(_txtLName);
            card.Controls.Add(MakeFieldLabel("Account Group", 260, 14));
            _cmbLGroup = MakeCombo(260, 34, 195, new[] { "Sundry Debtors", "Sundry Creditors", "Cash-in-Hand", "Bank Accounts", "Sales Accounts", "Purchase Accounts", "Direct Expenses", "Indirect Expenses", "Direct Incomes", "Indirect Incomes", "Capital Account", "Duties & Taxes", "Fixed Assets" });
            card.Controls.Add(_cmbLGroup);
            card.Controls.Add(MakeFieldLabel("Opening Balance", 470, 14));
            _txtLBal = MakeInput(470, 34, 120, "0");
            card.Controls.Add(_txtLBal);
            card.Controls.Add(MakeFieldLabel("Dr/Cr", 602, 14));
            _cmbLBType = MakeCombo(602, 34, 65, new[] { "Dr", "Cr" });
            card.Controls.Add(_cmbLBType);
            card.Controls.Add(MakeFieldLabel("GSTIN (Optional)", 682, 14));
            _txtLGstin = MakeInput(682, 34, 185);
            card.Controls.Add(_txtLGstin);
            var btnSave = MakePrimaryButton("Save Ledger", Theme.Emerald, 140, 34);
            btnSave.Location = new Point(14, 74);
            btnSave.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(_txtLName.Text)) { SetStatus("Enter a ledger name."); return; }
                try
                {
                    _db.AddLedger(_txtLName.Text, _cmbLGroup.Text, double.Parse(_txtLBal.Text), _cmbLBType.Text, _txtLGstin.Text);
                    SetStatus($"Saved ledger '{_txtLName.Text}'.");
                    _txtLName.Clear(); _txtLBal.Text = "0"; _txtLGstin.Clear();
                    RefreshAll();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "LedgerPro"); }
            };
            card.Controls.Add(btnSave);
            var spacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Theme.BgCanvas };
            _dgvLedgers = MakeStyledGrid();
            page.Controls.Add(_dgvLedgers);
            page.Controls.Add(spacer);
            page.Controls.Add(card);
        }

        private void BuildInventoryPage()
        {
            var page = CreatePage("Inventory");
            var card = new Panel { Dock = DockStyle.Top, Height = 128, BackColor = Theme.BgCard };
            card.Controls.Add(MakeFieldLabel("Item Name", 14, 12));
            _txtIName = MakeInput(14, 32, 220);
            card.Controls.Add(_txtIName);
            card.Controls.Add(MakeFieldLabel("HSN Code", 250, 12));
            _txtIHsn = MakeInput(250, 32, 110);
            card.Controls.Add(_txtIHsn);
            card.Controls.Add(MakeFieldLabel("Unit", 376, 12));
            _txtIUnit = MakeInput(376, 32, 75, "PCS");
            card.Controls.Add(_txtIUnit);
            card.Controls.Add(MakeFieldLabel("GST %", 468, 12));
            _cmbIGst = MakeCombo(468, 32, 80, new[] { "0", "5", "12", "18", "28" });
            _cmbIGst.SelectedItem = "18";
            card.Controls.Add(_cmbIGst);
            card.Controls.Add(MakeFieldLabel("Sale Rate (₹)", 565, 12));
            _txtISRate = MakeInput(565, 32, 105, "0");
            card.Controls.Add(_txtISRate);
            card.Controls.Add(MakeFieldLabel("Purchase Rate (₹)", 686, 12));
            _txtIPRate = MakeInput(686, 32, 115, "0");
            card.Controls.Add(_txtIPRate);
            card.Controls.Add(MakeFieldLabel("Opening Qty", 818, 12));
            _txtIQty = MakeInput(818, 32, 95, "0");
            card.Controls.Add(_txtIQty);
            var btnSave = MakePrimaryButton("Save Stock Item", Theme.Amber, 150, 34);
            btnSave.Location = new Point(14, 78);
            btnSave.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(_txtIName.Text)) { SetStatus("Enter an item name."); return; }
                try
                {
                    _db.AddItem(_txtIName.Text, _txtIHsn.Text, _txtIUnit.Text, double.Parse(_cmbIGst.Text), double.Parse(_txtISRate.Text), double.Parse(_txtIPRate.Text), double.Parse(_txtIQty.Text));
                    SetStatus($"Added stock item '{_txtIName.Text}'.");
                    _txtIName.Clear(); _txtIHsn.Clear();
                    RefreshAll();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "LedgerPro"); }
            };
            card.Controls.Add(btnSave);
            var spacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Theme.BgCanvas };
            _dgvItems = MakeStyledGrid();
            page.Controls.Add(_dgvItems);
            page.Controls.Add(spacer);
            page.Controls.Add(card);
        }

        private void BuildBillingPage()
        {
            var page = CreatePage("Billing");
            var header = new Panel { Dock = DockStyle.Top, Height = 136, BackColor = Theme.BgCard };
            header.Controls.Add(MakeFieldLabel("Invoice Type", 14, 12));
            _cmbBType = MakeCombo(14, 32, 115, new[] { "Sales", "Purchase" });
            header.Controls.Add(_cmbBType);
            header.Controls.Add(MakeFieldLabel("Date", 144, 12));
            _txtBDate = MakeInput(144, 32, 115, DateTime.Today.ToString("yyyy-MM-dd"));
            header.Controls.Add(_txtBDate);
            header.Controls.Add(MakeFieldLabel("Party Ledger", 274, 12));
            _cmbBParty = MakeCombo(274, 32, 230, Array.Empty<string>());
            header.Controls.Add(_cmbBParty);
            header.Controls.Add(MakeFieldLabel("GST Tax Mode", 520, 12));
            _cmbBTax = MakeCombo(520, 32, 210, new[] { "Intra-State (CGST+SGST)", "Inter-State (IGST)" });
            _cmbBTax.SelectedIndexChanged += (_, _) => RefreshCart();
            header.Controls.Add(_cmbBTax);
            header.Controls.Add(MakeFieldLabel("Select Item", 14, 72));
            _cmbBItem = MakeCombo(14, 92, 245, Array.Empty<string>());
            _cmbBItem.SelectedIndexChanged += (_, _) =>
            {
                var it = _items.FirstOrDefault(x => x.Name == _cmbBItem.Text);
                if (it != null) _txtBRate.Text = (_cmbBType.Text == "Sales" ? it.SaleRate : it.PurchaseRate).ToString();
            };
            header.Controls.Add(_cmbBItem);
            header.Controls.Add(MakeFieldLabel("Qty", 274, 72));
            _txtBQty = MakeInput(274, 92, 80, "1");
            header.Controls.Add(_txtBQty);
            header.Controls.Add(MakeFieldLabel("Rate (₹)", 368, 72));
            _txtBRate = MakeInput(368, 92, 110, "0");
            header.Controls.Add(_txtBRate);
            var btnAdd = MakePrimaryButton("+ Add Line", Theme.Sky, 115, 30);
            btnAdd.Location = new Point(494, 90);
            btnAdd.Click += (_, _) => AddCartLine();
            header.Controls.Add(btnAdd);
            var btnRemove = MakePrimaryButton("Remove Last", Theme.Crimson, 115, 30);
            btnRemove.Location = new Point(620, 90);
            btnRemove.Click += (_, _) => { if (_cart.Count > 0) { _cart.RemoveAt(_cart.Count - 1); RefreshCart(); } };
            header.Controls.Add(btnRemove);
            var btnClear = MakePrimaryButton("Clear", Theme.BgInput, 80, 30);
            btnClear.ForeColor = Theme.TextPrimary;
            btnClear.Location = new Point(746, 90);
            btnClear.Click += (_, _) => { _cart.Clear(); RefreshCart(); };
            header.Controls.Add(btnClear);
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 82, BackColor = Theme.BgCard, Padding = new Padding(16, 10, 16, 10) };
            _lblTaxable = new Label { Text = "Taxable: ₹0.00", Location = new Point(16, 12), AutoSize = true, ForeColor = Theme.TextMuted, Font = new Font("Segoe UI", 9.5f) };
            _lblGstBreakup = new Label { Text = "CGST: ₹0.00  |  SGST: ₹0.00", Location = new Point(16, 38), AutoSize = true, ForeColor = Theme.Amber, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            _lblBillTotal = new Label { Text = "₹0.00", Location = new Point(410, 20), AutoSize = true, ForeColor = Theme.Emerald, Font = new Font("Segoe UI", 18, FontStyle.Bold) };
            var btnSave = MakePrimaryButton("Save & Print GST Invoice", Theme.Emerald, 220, 44);
            btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSave.Location = new Point(800, 18);
            btnSave.Click += (_, _) => SaveInvoice();
            footer.Controls.AddRange(new Control[] { _lblTaxable, _lblGstBreakup, _lblBillTotal, btnSave });
            var spacer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgCanvas };
            _dgvCart = MakeStyledGrid();
            page.Controls.Add(_dgvCart);
            page.Controls.Add(spacer);
            page.Controls.Add(header);
            page.Controls.Add(footer);
        }

        private void AddCartLine()
        {
            var it = _items.FirstOrDefault(x => x.Name == _cmbBItem.Text);
            if (it == null) { MessageBox.Show("Select an item first.", "LedgerPro"); return; }
            if (!double.TryParse(_txtBQty.Text, out double qty) || !double.TryParse(_txtBRate.Text, out double rate) || qty <= 0)
            { MessageBox.Show("Enter valid Qty and Rate.", "LedgerPro"); return; }
            double taxable = Math.Round(qty * rate, 2);
            double gstAmt = Math.Round(taxable * it.GstRate / 100.0, 2);
            _cart.Add(new CartLine { ItemId = it.Id, Name = it.Name, Hsn = it.Hsn, Qty = qty, Rate = rate, GstRate = it.GstRate, Taxable = taxable, GstAmt = gstAmt, Total = Math.Round(taxable + gstAmt, 2) });
            RefreshCart();
        }

        private void RefreshCart()
        {
            _dgvCart.DataSource = null;
            _dgvCart.DataSource = _cart.Select(x => new { x.Name, x.Hsn, x.Qty, x.Rate, x.Taxable, GST = $"{x.GstRate}%", x.GstAmt, x.Total }).ToList();
            double taxable = _cart.Sum(x => x.Taxable);
            double gst = _cart.Sum(x => x.GstAmt);
            double grand = _cart.Sum(x => x.Total);
            _lblTaxable.Text = $"Taxable Value: ₹{taxable:N2}";
            _lblGstBreakup.Text = _cmbBTax.Text.Contains("Intra-State")
                ? $"CGST: ₹{gst / 2:N2}   |   SGST: ₹{gst / 2:N2}"
                : $"IGST: ₹{gst:N2}";
            _lblBillTotal.Text = $"Grand Total: ₹{grand:N2}";
        }

        private void SaveInvoice()
        {
            if (_cart.Count == 0) { MessageBox.Show("Add at least one item.", "LedgerPro"); return; }
            var party = _ledgers.FirstOrDefault(x => x.Name == _cmbBParty.Text);
            if (party == null) { MessageBox.Show("Select a Party Ledger.", "LedgerPro"); return; }
            var (vNo, grand) = _db.PostGstInvoice(_txtBDate.Text, _cmbBType.Text, party.Id, _cmbBTax.Text, _cart, $"{_cmbBType.Text} Invoice - {party.Name}");
            PrintHtmlInvoice(vNo, _txtBDate.Text, _cmbBType.Text, party, _cmbBTax.Text, _cart, grand);
            _cart.Clear();
            RefreshCart();
            RefreshAll();
            SetStatus($"Saved {_cmbBType.Text} Invoice {vNo} (₹{grand:N2}).");
        }

        private void PrintHtmlInvoice(string vNo, string vDate, string vType, LedgerModel party, string taxType, List<CartLine> items, double grand)
        {
            double taxable = items.Sum(x => x.Taxable);
            double gst = items.Sum(x => x.GstAmt);
            var sb = new StringBuilder();
            sb.Append($"<!DOCTYPE html><html><head><meta charset='utf-8'><title>{vNo}</title><style>");
            sb.Append("body{font-family:Segoe UI,Arial,sans-serif;margin:32px;color:#0f172a;} .hdr{background:#0f172a;color:#fff;padding:18px 24px;border-radius:8px;display:flex;justify-content:space-between;align-items:center;}");
            sb.Append("table{width:100%;border-collapse:collapse;margin-top:20px;} th{background:#f1f5f9;text-align:right;padding:9px;border:1px solid #cbd5e1;} td{padding:8px;border:1px solid #cbd5e1;text-align:right;} th:nth-child(2),td:nth-child(2){text-align:left;}");
            sb.Append(".totals{margin-top:18px;text-align:right;font-size:15px;} .grand{font-size:20px;font-weight:700;color:#059669;}</style></head><body>");
            sb.Append($"<div class='hdr'><div><h2 style='margin:0;'>LEDGERPRO TAX INVOICE</h2><small>{vType.ToUpper()} • {taxType}</small></div><div style='text-align:right;'><b>{vNo}</b><br>{vDate}</div></div>");
            sb.Append($"<p><b>Party:</b> {party.Name} &nbsp;&nbsp;|&nbsp;&nbsp; <b>GSTIN:</b> {(string.IsNullOrWhiteSpace(party.Gstin) ? "Unregistered" : party.Gstin)}</p>");
            sb.Append("<table><tr><th>#</th><th>Item Description</th><th>HSN</th><th>Qty</th><th>Rate</th><th>Taxable</th><th>GST%</th><th>Tax Amt</th><th>Total</th></tr>");
            for (int i = 0; i < items.Count; i++)
            {
                var x = items[i];
                sb.Append($"<tr><td>{i + 1}</td><td>{x.Name}</td><td>{x.Hsn}</td><td>{x.Qty}</td><td>{x.Rate:N2}</td><td>{x.Taxable:N2}</td><td>{x.GstRate}%</td><td>{x.GstAmt:N2}</td><td>{x.Total:N2}</td></tr>");
            }
            sb.Append($"</table><div class='totals'><div>Taxable Value: ₹{taxable:N2}</div>");
            if (taxType.Contains("Intra-State")) sb.Append($"<div>CGST: ₹{gst / 2:N2} &nbsp;|&nbsp; SGST: ₹{gst / 2:N2}</div>");
            else sb.Append($"<div>IGST: ₹{gst:N2}</div>");
            sb.Append($"<div class='grand'>Grand Total: ₹{grand:N2}</div></div><script>window.print();</script></body></html>");
            var path = Path.Combine(AppContext.BaseDirectory, $"invoice_{vNo}.html");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private void BuildVouchersPage()
        {
            var page = CreatePage("Vouchers");
            var card = new Panel { Location = new Point(0, 0), Size = new Size(760, 290), BackColor = Theme.BgCard };
            var title = new Label { Text = "DOUBLE-ENTRY VOUCHER POSTING", Location = new Point(22, 18), AutoSize = true, ForeColor = Theme.Emerald, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
            card.Controls.Add(title);
            card.Controls.Add(MakeFieldLabel("Voucher Type", 22, 54));
            _cmbVType = MakeCombo(22, 74, 210, new[] { "Receipt", "Payment", "Contra", "Journal" });
            card.Controls.Add(_cmbVType);
            card.Controls.Add(MakeFieldLabel("Date", 260, 54));
            _txtVDate = MakeInput(260, 74, 180, DateTime.Today.ToString("yyyy-MM-dd"));
            card.Controls.Add(_txtVDate);
            card.Controls.Add(MakeFieldLabel("Debit (Dr) Ledger", 22, 118));
            _cmbVDr = MakeCombo(22, 138, 330, Array.Empty<string>());
            card.Controls.Add(_cmbVDr);
            card.Controls.Add(MakeFieldLabel("Credit (Cr) Ledger", 380, 118));
            _cmbVCr = MakeCombo(380, 138, 330, Array.Empty<string>());
            card.Controls.Add(_cmbVCr);
            card.Controls.Add(MakeFieldLabel("Amount (₹)", 22, 182));
            _txtVAmt = MakeInput(22, 202, 210);
            card.Controls.Add(_txtVAmt);
            card.Controls.Add(MakeFieldLabel("Narration", 260, 182));
            _txtVNarr = MakeInput(260, 202, 450);
            card.Controls.Add(_txtVNarr);
            var btnPost = MakePrimaryButton("Post Voucher", Theme.Emerald, 170, 38);
            btnPost.Location = new Point(22, 240);
            btnPost.Click += (_, _) =>
            {
                var drId = _db.GetLedgerId(_cmbVDr.Text);
                var crId = _db.GetLedgerId(_cmbVCr.Text);
                if (drId == null || crId == null || drId == crId) { MessageBox.Show("Choose two different ledgers."); return; }
                if (!double.TryParse(_txtVAmt.Text, out double amt) || amt <= 0) { MessageBox.Show("Enter a positive amount."); return; }
                var vNo = _db.PostSimpleVoucher(_txtVDate.Text, _cmbVType.Text, drId.Value, crId.Value, amt, _txtVNarr.Text);
                _txtVAmt.Clear(); _txtVNarr.Clear();
                RefreshAll();
                SetStatus($"Posted {_cmbVType.Text} Voucher {vNo} (₹{amt:N2}).");
            };
            card.Controls.Add(btnPost);
            page.Controls.Add(card);
        }

        private void BuildReportsPage()
        {
            var page = CreatePage("Reports");
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.BgCard, Padding = new Padding(8, 8, 8, 6) };
            var bDay = MakePrimaryButton("Day Book", Theme.BgInput, 95, 34); bDay.ForeColor = Theme.TextPrimary;
            bDay.Click += (_, _) => { _dgvReport.DataSource = _db.GetDayBook(); _lblReportFooter.Text = "Day Book Loaded"; };
            var bTb = MakePrimaryButton("Trial Balance", Theme.BgInput, 110, 34); bTb.ForeColor = Theme.TextPrimary;
            bTb.Click += (_, _) =>
            {
                var (dt, dr, cr) = _db.GetTrialBalance();
                _dgvReport.DataSource = dt;
                _lblReportFooter.Text = $"Total Debit: ₹{dr:N2}   |   Total Credit: ₹{cr:N2}";
            };
            var bPl = MakePrimaryButton("Profit & Loss", Theme.BgInput, 110, 34); bPl.ForeColor = Theme.TextPrimary;
            bPl.Click += (_, _) =>
            {
                var (dt, np) = _db.GetProfitAndLoss();
                _dgvReport.DataSource = dt;
                _lblReportFooter.Text = $"{(np >= 0 ? "Net Profit" : "Net Loss")}: ₹{Math.Abs(np):N2}";
            };
            var bBs = MakePrimaryButton("Balance Sheet", Theme.BgInput, 115, 34); bBs.ForeColor = Theme.TextPrimary;
            bBs.Click += (_, _) =>
            {
                var (dt, a, l) = _db.GetBalanceSheet();
                _dgvReport.DataSource = dt;
                _lblReportFooter.Text = $"Assets: ₹{a:N2}   |   Liabilities & Equity: ₹{l:N2}";
            };
            var bStock = MakePrimaryButton("Stock Summary", Theme.BgInput, 118, 34); bStock.ForeColor = Theme.TextPrimary;
            bStock.Click += (_, _) =>
            {
                var list = _items.Select(i => new { i.Name, i.Hsn, i.Unit, i.StockQty, i.PurchaseRate, StockValue = Math.Round(i.StockQty * i.PurchaseRate, 2) }).ToList();
                _dgvReport.DataSource = list;
                _lblReportFooter.Text = $"Total Stock Valuation: ₹{list.Sum(x => x.StockValue):N2}";
            };
            _cmbRLedger = MakeCombo(0, 0, 170, Array.Empty<string>());
            _cmbRLedger.Margin = new Padding(12, 6, 4, 0);
            var bStmt = MakePrimaryButton("Statement", Theme.Sky, 95, 34);
            bStmt.Click += (_, _) =>
            {
                var id = _db.GetLedgerId(_cmbRLedger.Text);
                if (id == null) return;
                var (dt, bal) = _db.GetLedgerStatement(id.Value);
                _dgvReport.DataSource = dt;
                _lblReportFooter.Text = $"Closing Balance: ₹{Math.Abs(bal):N2} {(bal >= 0 ? "Dr" : "Cr")}";
            };
            var bCsv = MakePrimaryButton("Export CSV", Theme.Emerald, 105, 34);
            bCsv.Click += (_, _) => ExportGridToCsv(_dgvReport);
            bar.Controls.AddRange(new Control[] { bDay, bTb, bPl, bBs, bStock, _cmbRLedger, bStmt, bCsv });
            var spacer = new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Theme.BgCanvas };
            _lblReportFooter = new Label { Dock = DockStyle.Bottom, Height = 36, ForeColor = Theme.Emerald, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _dgvReport = MakeStyledGrid();
            page.Controls.Add(_dgvReport);
            page.Controls.Add(spacer);
            page.Controls.Add(bar);
            page.Controls.Add(_lblReportFooter);
        }

        private void ExportGridToCsv(DataGridView grid)
        {
            if (grid.Columns.Count == 0) { MessageBox.Show("Load a report first."); return; }
            using var sfd = new SaveFileDialog { Filter = "CSV Files (*.csv)|*.csv", FileName = $"LedgerPro_Report_{DateTime.Now:yyyyMMdd_HHmm}.csv" };
            if (sfd.ShowDialog() != DialogResult.OK) return;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", grid.Columns.Cast<DataGridViewColumn>().Select(c => $"\"{c.HeaderText}\"")));
            foreach (DataGridViewRow row in grid.Rows)
            {
                var vals = row.Cells.Cast<DataGridViewCell>().Select(c => $"\"{(c.Value?.ToString() ?? "").Replace("\"", "\"\"")}\"");
                sb.AppendLine(string.Join(",", vals));
            }
            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            SetStatus($"Exported CSV to {sfd.FileName}");
        }

        private void RefreshAll()
        {
            _ledgers = _db.GetLedgers();
            _items = _db.GetItems();
            _dgvLedgers.DataSource = _ledgers;
            _dgvItems.DataSource = _items;
            _dgvRecent.DataSource = _db.GetDayBook(25);
            var lNames = _ledgers.Select(x => x.Name).ToArray();
            var iNames = _items.Select(x => x.Name).ToArray();
            foreach (var cmb in new[] { _cmbBParty, _cmbVDr, _cmbVCr, _cmbRLedger })
            {
                var prev = cmb.Text;
                cmb.Items.Clear();
                cmb.Items.AddRange(lNames);
                if (cmb.Items.Contains(prev)) cmb.SelectedItem = prev;
                else if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
            }
            _cmbBItem.Items.Clear();
            _cmbBItem.Items.AddRange(iNames);
            if (_cmbBItem.Items.Count > 0) _cmbBItem.SelectedIndex = 0;
            var (sales, purch, cash, stock) = _db.GetDashboardMetrics();
            _kpiSales.Text = $"₹{sales:N2}";
            _kpiPurch.Text = $"₹{purch:N2}";
            _kpiCash.Text = $"₹{cash:N2}";
            _kpiStock.Text = $"₹{stock:N2}";
        }

        private void SetStatus(string msg) => _lblStatus.Text = $"{DateTime.Now:HH:mm:ss}  •  {msg}";
        private Label MakeFieldLabel(string text, int x, int y) =>
            new Label { Text = text.ToUpperInvariant(), Location = new Point(x, y), AutoSize = true, ForeColor = Theme.TextMuted, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold) };
        private TextBox MakeInput(int x, int y, int width, string defaultText = "") =>
            new TextBox { Location = new Point(x, y), Width = width, Text = defaultText, BackColor = Theme.BgInput, ForeColor = Theme.TextPrimary, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f) };

        private ComboBox MakeCombo(int x, int y, int width, string[] items)
        {
            var c = new ComboBox { Location = new Point(x, y), Width = width, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.BgInput, ForeColor = Theme.TextPrimary, Font = new Font("Segoe UI", 10f) };
            if (items.Length > 0) { c.Items.AddRange(items); c.SelectedIndex = 0; }
            return c;
        }

        private Button MakePrimaryButton(string text, Color bg, int w, int h)
        {
            var b = new Button
            {
                Text = text, Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = bg,
                ForeColor = bg == Theme.BgInput ? Theme.TextPrimary : Color.FromArgb(10, 14, 20),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private DataGridView MakeStyledGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Theme.BgCard,
                BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Theme.Border, EnableHeadersVisualStyles = false, RowTemplate = { Height = 34 }
            };
            g.ColumnHeadersHeight = 38;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgSidebar, ForeColor = Theme.TextMuted,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold), Padding = new Padding(8, 0, 8, 0)
            };
            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgCard, ForeColor = Theme.TextPrimary,
                SelectionBackColor = Theme.BgHover, SelectionForeColor = Theme.Emerald,
                Padding = new Padding(8, 0, 8, 0)
            };
            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.BgRowAlt, ForeColor = Theme.TextPrimary,
                SelectionBackColor = Theme.BgHover, SelectionForeColor = Theme.Emerald
            };
            return g;
        }
    }
}