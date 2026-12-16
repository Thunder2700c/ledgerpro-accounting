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
                );
            ";
            cmd.ExecuteNonQuery();

            var defaults = new[]
            {
                ("Cash", "Cash-in-Hand", "Dr"),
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
            cmd.Parameters.AddWithValue("$gst", gstin.Trim());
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
            cmd.Parameters.AddWithValue("$u", unit.Trim());
            cmd.Parameters.AddWithValue("$g", gst);
            cmd.Parameters.AddWithValue("$sr", sRate);
            cmd.Parameters.AddWithValue("$pr", pRate);
            cmd.Parameters.AddWithValue("$q", qty);
            cmd.ExecuteNonQuery();
        }

        private string NextVoucherNo(SqliteConnection conn, string vType)
        {
            var prefix = vType.Substring(0, Math.Min(3, vType.Length)).ToUpper();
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
                    else
                    {
                        InsertEntry(conn, tx, vId, igstId, 0, totalGst);
                    }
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
                    else
                    {
                        InsertEntry(conn, tx, vId, igstId, totalGst, 0);
                    }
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

        public (double sales, double purchases) GetTotals()
        {
            using var conn = GetConn();
            using var c1 = conn.CreateCommand();
            c1.CommandText = "SELECT COALESCE(SUM(total_amount),0) FROM vouchers WHERE v_type='Sales'";
            double s = Convert.ToDouble(c1.ExecuteScalar());

            using var c2 = conn.CreateCommand();
            c2.CommandText = "SELECT COALESCE(SUM(total_amount),0) FROM vouchers WHERE v_type='Purchase'";
            double p = Convert.ToDouble(c2.ExecuteScalar());

            return (s, p);
        }

        public DataTable GetDayBook()
        {
            var dt = new DataTable();
            dt.Columns.AddRange(new[] { new DataColumn("Date"), new DataColumn("Voucher No"), new DataColumn("Type"), new DataColumn("Party"), new DataColumn("Amount"), new DataColumn("Narration") });
            using var conn = GetConn();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT v.v_date, v.v_no, v.v_type, COALESCE(l.name, '-'), v.total_amount, v.narration
                                FROM vouchers v LEFT JOIN ledgers l ON v.party_ledger_id = l.id ORDER BY v.id DESC";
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
            using var conn = GetConn();
            foreach (var l in GetLedgers())
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COALESCE(SUM(dr_amount),0), COALESCE(SUM(cr_amount),0) FROM voucher_entries WHERE ledger_id = $id";
                cmd.Parameters.AddWithValue("$id", l.Id);
                using var r = cmd.ExecuteReader();
                r.Read();
                double dr = r.GetDouble(0) + (l.BalanceType == "Dr" ? l.OpeningBalance : 0);
                double cr = r.GetDouble(1) + (l.BalanceType == "Cr" ? l.OpeningBalance : 0);
                double net = dr - cr;
                if (Math.Abs(net) > 0.001)
                {
                    if (net > 0) { totDr += net; dt.Rows.Add(l.Name, l.GroupName, net.ToString("N2"), ""); }
                    else { totCr += -net; dt.Rows.Add(l.Name, l.GroupName, "", (-net).ToString("N2")); }
                }
            }
            return (dt, totDr, totCr);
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

        private Label _lblSales = null!, _lblPurch = null!, _lblLedgers = null!, _lblItems = null!;
        private TextBox _txtLName = null!, _txtLBal = null!, _txtLGstin = null!;
        private ComboBox _cmbLGroup = null!, _cmbLBType = null!;
        private DataGridView _dgvLedgers = null!;

        private TextBox _txtIName = null!, _txtIHsn = null!, _txtIUnit = null!, _txtISRate = null!, _txtIPRate = null!, _txtIQty = null!;
        private ComboBox _cmbIGst = null!;
        private DataGridView _dgvItems = null!;

        private ComboBox _cmbBType = null!, _cmbBParty = null!, _cmbBTax = null!, _cmbBItem = null!;
        private TextBox _txtBDate = null!, _txtBQty = null!, _txtBRate = null!;
        private DataGridView _dgvCart = null!;
        private Label _lblBillTotal = null!;

        private ComboBox _cmbVType = null!, _cmbVDr = null!, _cmbVCr = null!;
        private TextBox _txtVDate = null!, _txtVAmt = null!, _txtVNarr = null!;

        private ComboBox _cmbRLedger = null!;
        private DataGridView _dgvReport = null!;
        private Label _lblReportFooter = null!;

        public MainForm()
        {
            Text = "LedgerPro — Accounting & GST Inventory";
            Size = new Size(1180, 720);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildDashboardTab());
            tabs.TabPages.Add(BuildLedgersTab());
            tabs.TabPages.Add(BuildInventoryTab());
            tabs.TabPages.Add(BuildBillingTab());
            tabs.TabPages.Add(BuildVouchersTab());
            tabs.TabPages.Add(BuildReportsTab());
            Controls.Add(tabs);

            RefreshAll();
        }

        private TabPage BuildDashboardTab()
        {
            var tab = new TabPage("Dashboard") { Padding = new Padding(20) };
            var title = new Label { Text = "LedgerPro — Accounting & GST Billing", Font = new Font("Segoe UI", 18, FontStyle.Bold), AutoSize = true, Location = new Point(20, 20) };
            tab.Controls.Add(title);

            _lblSales = MakeCard(tab, "Total Sales (₹)", 20, 80);
            _lblPurch = MakeCard(tab, "Total Purchases (₹)", 290, 80);
            _lblLedgers = MakeCard(tab, "Total Ledgers", 560, 80);
            _lblItems = MakeCard(tab, "Inventory Items", 830, 80);

            var btnRefresh = new Button { Text = "Refresh Dashboard", Location = new Point(20, 200), Size = new Size(160, 36) };
            btnRefresh.Click += (_, _) => RefreshAll();
            tab.Controls.Add(btnRefresh);
            return tab;
        }

        private Label MakeCard(Control parent, string title, int x, int y)
        {
            var grp = new GroupBox { Text = title, Location = new Point(x, y), Size = new Size(250, 95) };
            var lbl = new Label { Text = "0", Font = new Font("Segoe UI", 16, FontStyle.Bold), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            grp.Controls.Add(lbl);
            parent.Controls.Add(grp);
            return lbl;
        }

        private TabPage BuildLedgersTab()
        {
            var tab = new TabPage("Ledgers") { Padding = new Padding(10) };
            var pnl = new GroupBox { Text = "Create New Ledger", Dock = DockStyle.Top, Height = 105 };

            pnl.Controls.Add(new Label { Text = "Name:", Location = new Point(15, 28), AutoSize = true });
            _txtLName = new TextBox { Location = new Point(70, 25), Width = 200 };
            pnl.Controls.Add(_txtLName);

            pnl.Controls.Add(new Label { Text = "Group:", Location = new Point(285, 28), AutoSize = true });
            _cmbLGroup = new ComboBox { Location = new Point(340, 25), Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbLGroup.Items.AddRange(new object[] { "Sundry Debtors", "Sundry Creditors", "Cash-in-Hand", "Bank Accounts", "Sales Accounts", "Purchase Accounts", "Direct Expenses", "Indirect Expenses", "Capital Account", "Duties & Taxes" });
            _cmbLGroup.SelectedIndex = 0;
            pnl.Controls.Add(_cmbLGroup);

            pnl.Controls.Add(new Label { Text = "Opening Bal:", Location = new Point(535, 28), AutoSize = true });
            _txtLBal = new TextBox { Location = new Point(625, 25), Width = 90, Text = "0" };
            pnl.Controls.Add(_txtLBal);

            _cmbLBType = new ComboBox { Location = new Point(725, 25), Width = 55, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbLBType.Items.AddRange(new object[] { "Dr", "Cr" });
            _cmbLBType.SelectedIndex = 0;
            pnl.Controls.Add(_cmbLBType);

            pnl.Controls.Add(new Label { Text = "GSTIN:", Location = new Point(15, 65), AutoSize = true });
            _txtLGstin = new TextBox { Location = new Point(70, 62), Width = 200 };
            pnl.Controls.Add(_txtLGstin);

            var btnSave = new Button { Text = "Save Ledger", Location = new Point(285, 60), Size = new Size(120, 30) };
            btnSave.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(_txtLName.Text)) { MessageBox.Show("Ledger name required."); return; }
                try
                {
                    _db.AddLedger(_txtLName.Text, _cmbLGroup.Text, double.Parse(_txtLBal.Text), _cmbLBType.Text, _txtLGstin.Text);
                    _txtLName.Clear(); _txtLBal.Text = "0"; _txtLGstin.Clear();
                    RefreshAll();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            };
            pnl.Controls.Add(btnSave);

            _dgvLedgers = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToAddRows = false };
            tab.Controls.Add(_dgvLedgers);
            tab.Controls.Add(pnl);
            return tab;
        }

        private TabPage BuildInventoryTab()
        {
            var tab = new TabPage("Inventory") { Padding = new Padding(10) };
            var pnl = new GroupBox { Text = "Add Stock Item", Dock = DockStyle.Top, Height = 105 };

            pnl.Controls.Add(new Label { Text = "Item:", Location = new Point(15, 28), AutoSize = true });
            _txtIName = new TextBox { Location = new Point(60, 25), Width = 180 };
            pnl.Controls.Add(_txtIName);

            pnl.Controls.Add(new Label { Text = "HSN:", Location = new Point(255, 28), AutoSize = true });
            _txtIHsn = new TextBox { Location = new Point(295, 25), Width = 100 };
            pnl.Controls.Add(_txtIHsn);

            pnl.Controls.Add(new Label { Text = "Unit:", Location = new Point(410, 28), AutoSize = true });
            _txtIUnit = new TextBox { Location = new Point(450, 25), Width = 60, Text = "PCS" };
            pnl.Controls.Add(_txtIUnit);

            pnl.Controls.Add(new Label { Text = "GST %:", Location = new Point(525, 28), AutoSize = true });
            _cmbIGst = new ComboBox { Location = new Point(575, 25), Width = 65 };
            _cmbIGst.Items.AddRange(new object[] { "0", "5", "12", "18", "28" });
            _cmbIGst.Text = "18";
            pnl.Controls.Add(_cmbIGst);

            pnl.Controls.Add(new Label { Text = "Sale Rate:", Location = new Point(15, 65), AutoSize = true });
            _txtISRate = new TextBox { Location = new Point(85, 62), Width = 90, Text = "0" };
            pnl.Controls.Add(_txtISRate);

            pnl.Controls.Add(new Label { Text = "Purchase Rate:", Location = new Point(190, 65), AutoSize = true });
            _txtIPRate = new TextBox { Location = new Point(290, 62), Width = 90, Text = "0" };
            pnl.Controls.Add(_txtIPRate);

            pnl.Controls.Add(new Label { Text = "Opening Qty:", Location = new Point(395, 65), AutoSize = true });
            _txtIQty = new TextBox { Location = new Point(485, 62), Width = 70, Text = "0" };
            pnl.Controls.Add(_txtIQty);

            var btnSave = new Button { Text = "Save Item", Location = new Point(575, 60), Size = new Size(110, 30) };
            btnSave.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(_txtIName.Text)) { MessageBox.Show("Item name required."); return; }
                try
                {
                    _db.AddItem(_txtIName.Text, _txtIHsn.Text, _txtIUnit.Text, double.Parse(_cmbIGst.Text), double.Parse(_txtISRate.Text), double.Parse(_txtIPRate.Text), double.Parse(_txtIQty.Text));
                    _txtIName.Clear(); _txtIHsn.Clear();
                    RefreshAll();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            };
            pnl.Controls.Add(btnSave);

            _dgvItems = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToAddRows = false };
            tab.Controls.Add(_dgvItems);
            tab.Controls.Add(pnl);
            return tab;
        }

        private TabPage BuildBillingTab()
        {
            var tab = new TabPage("GST Billing") { Padding = new Padding(10) };

            var top = new GroupBox { Text = "Invoice Header & Line Item", Dock = DockStyle.Top, Height = 115 };
            top.Controls.Add(new Label { Text = "Type:", Location = new Point(15, 28), AutoSize = true });
            _cmbBType = new ComboBox { Location = new Point(60, 25), Width = 95, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbBType.Items.AddRange(new object[] { "Sales", "Purchase" });
            _cmbBType.SelectedIndex = 0;
            top.Controls.Add(_cmbBType);

            top.Controls.Add(new Label { Text = "Date:", Location = new Point(170, 28), AutoSize = true });
            _txtBDate = new TextBox { Location = new Point(210, 25), Width = 100, Text = DateTime.Today.ToString("yyyy-MM-dd") };
            top.Controls.Add(_txtBDate);

            top.Controls.Add(new Label { Text = "Party:", Location = new Point(325, 28), AutoSize = true });
            _cmbBParty = new ComboBox { Location = new Point(370, 25), Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
            top.Controls.Add(_cmbBParty);

            top.Controls.Add(new Label { Text = "Tax:", Location = new Point(585, 28), AutoSize = true });
            _cmbBTax = new ComboBox { Location = new Point(620, 25), Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbBTax.Items.AddRange(new object[] { "Intra-State (CGST+SGST)", "Inter-State (IGST)" });
            _cmbBTax.SelectedIndex = 0;
            top.Controls.Add(_cmbBTax);

            top.Controls.Add(new Label { Text = "Item:", Location = new Point(15, 70), AutoSize = true });
            _cmbBItem = new ComboBox { Location = new Point(60, 67), Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbBItem.SelectedIndexChanged += (_, _) =>
            {
                var it = _items.FirstOrDefault(x => x.Name == _cmbBItem.Text);
                if (it != null) _txtBRate.Text = (_cmbBType.Text == "Sales" ? it.SaleRate : it.PurchaseRate).ToString();
            };
            top.Controls.Add(_cmbBItem);

            top.Controls.Add(new Label { Text = "Qty:", Location = new Point(295, 70), AutoSize = true });
            _txtBQty = new TextBox { Location = new Point(330, 67), Width = 70, Text = "1" };
            top.Controls.Add(_txtBQty);

            top.Controls.Add(new Label { Text = "Rate:", Location = new Point(415, 70), AutoSize = true });
            _txtBRate = new TextBox { Location = new Point(455, 67), Width = 90 };
            top.Controls.Add(_txtBRate);

            var btnAdd = new Button { Text = "Add to Bill", Location = new Point(560, 65), Size = new Size(100, 28) };
            btnAdd.Click += (_, _) => AddCartLine();
            top.Controls.Add(btnAdd);

            var btnClear = new Button { Text = "Clear", Location = new Point(670, 65), Size = new Size(75, 28) };
            btnClear.Click += (_, _) => { _cart.Clear(); RefreshCart(); };
            top.Controls.Add(btnClear);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 50 };
            _lblBillTotal = new Label { Text = "Grand Total: ₹0.00", Font = new Font("Segoe UI", 13, FontStyle.Bold), Location = new Point(10, 12), AutoSize = true };
            bottom.Controls.Add(_lblBillTotal);

            var btnSave = new Button { Text = "Save & Print Invoice", Size = new Size(170, 36), Anchor = AnchorStyles.Right | AnchorStyles.Top, Location = new Point(950, 8) };
            btnSave.Click += (_, _) => SaveInvoice();
            bottom.Controls.Add(btnSave);

            _dgvCart = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToAddRows = false };
            tab.Controls.Add(_dgvCart);
            tab.Controls.Add(top);
            tab.Controls.Add(bottom);
            return tab;
        }

        private void AddCartLine()
        {
            var it = _items.FirstOrDefault(x => x.Name == _cmbBItem.Text);
            if (it == null) { MessageBox.Show("Select an item."); return; }
            if (!double.TryParse(_txtBQty.Text, out double qty) || !double.TryParse(_txtBRate.Text, out double rate))
            { MessageBox.Show("Invalid Qty or Rate."); return; }

            double taxable = Math.Round(qty * rate, 2);
            double gstAmt = Math.Round(taxable * it.GstRate / 100.0, 2);
            _cart.Add(new CartLine
            {
                ItemId = it.Id, Name = it.Name, Hsn = it.Hsn, Qty = qty, Rate = rate,
                GstRate = it.GstRate, Taxable = taxable, GstAmt = gstAmt, Total = Math.Round(taxable + gstAmt, 2)
            });
            RefreshCart();
        }

        private void RefreshCart()
        {
            _dgvCart.DataSource = null;
            _dgvCart.DataSource = _cart.Select(x => new { x.Name, x.Hsn, x.Qty, x.Rate, x.Taxable, x.GstRate, x.GstAmt, x.Total }).ToList();
            _lblBillTotal.Text = $"Grand Total: ₹{_cart.Sum(x => x.Total):N2}";
        }

        private void SaveInvoice()
        {
            if (_cart.Count == 0) { MessageBox.Show("Cart is empty."); return; }
            var partyId = _db.GetLedgerId(_cmbBParty.Text);
            if (partyId == null) { MessageBox.Show("Select a Party Ledger."); return; }

            var (vNo, grand) = _db.PostGstInvoice(_txtBDate.Text, _cmbBType.Text, partyId.Value, _cmbBTax.Text, _cart, $"{_cmbBType.Text} Invoice to {_cmbBParty.Text}");
            PrintHtmlInvoice(vNo, _txtBDate.Text, _cmbBType.Text, _cmbBParty.Text, _cmbBTax.Text, _cart, grand);
            _cart.Clear();
            RefreshCart();
            RefreshAll();
            MessageBox.Show($"Saved {_cmbBType.Text} Invoice {vNo} (₹{grand:N2}).");
        }

        private void PrintHtmlInvoice(string vNo, string vDate, string vType, string party, string taxType, List<CartLine> items, double grand)
        {
            var sb = new StringBuilder();
            sb.Append($"<!DOCTYPE html><html><head><meta charset='utf-8'><title>{vNo}</title>");
            sb.Append("<style>body{font-family:Segoe UI,Arial;margin:30px;}table{width:100%;border-collapse:collapse;margin-top:15px;}th,td{border:1px solid #333;padding:6px;text-align:right;}th:nth-child(2),td:nth-child(2){text-align:left;}</style></head><body>");
            sb.Append($"<h2>LEDGERPRO — GST {vType.ToUpper()} INVOICE</h2>");
            sb.Append($"<p><b>Invoice:</b> {vNo} | <b>Date:</b> {vDate} | <b>Party:</b> {party} | <b>Tax:</b> {taxType}</p>");
            sb.Append("<table><tr><th>#</th><th>Item</th><th>HSN</th><th>Qty</th><th>Rate</th><th>Taxable</th><th>GST%</th><th>GST Amt</th><th>Total</th></tr>");
            for (int i = 0; i < items.Count; i++)
            {
                var x = items[i];
                sb.Append($"<tr><td>{i + 1}</td><td>{x.Name}</td><td>{x.Hsn}</td><td>{x.Qty}</td><td>{x.Rate:N2}</td><td>{x.Taxable:N2}</td><td>{x.GstRate}%</td><td>{x.GstAmt:N2}</td><td>{x.Total:N2}</td></tr>");
            }
            sb.Append($"</table><h3 style='text-align:right;'>Grand Total: ₹{grand:N2}</h3><script>window.print();</script></body></html>");
            var path = Path.Combine(AppContext.BaseDirectory, $"invoice_{vNo}.html");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private TabPage BuildVouchersTab()
        {
            var tab = new TabPage("Vouchers") { Padding = new Padding(20) };
            var grp = new GroupBox { Text = "Post Accounting Voucher (Dr/Cr)", Location = new Point(20, 20), Size = new Size(760, 230) };

            grp.Controls.Add(new Label { Text = "Voucher Type:", Location = new Point(20, 35), AutoSize = true });
            _cmbVType = new ComboBox { Location = new Point(130, 32), Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbVType.Items.AddRange(new object[] { "Receipt", "Payment", "Contra", "Journal" });
            _cmbVType.SelectedIndex = 0;
            grp.Controls.Add(_cmbVType);

            grp.Controls.Add(new Label { Text = "Date:", Location = new Point(360, 35), AutoSize = true });
            _txtVDate = new TextBox { Location = new Point(450, 32), Width = 160, Text = DateTime.Today.ToString("yyyy-MM-dd") };
            grp.Controls.Add(_txtVDate);

            grp.Controls.Add(new Label { Text = "Debit (Dr):", Location = new Point(20, 80), AutoSize = true });
            _cmbVDr = new ComboBox { Location = new Point(130, 77), Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
            grp.Controls.Add(_cmbVDr);

            grp.Controls.Add(new Label { Text = "Credit (Cr):", Location = new Point(360, 80), AutoSize = true });
            _cmbVCr = new ComboBox { Location = new Point(450, 77), Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
            grp.Controls.Add(_cmbVCr);

            grp.Controls.Add(new Label { Text = "Amount (₹):", Location = new Point(20, 125), AutoSize = true });
            _txtVAmt = new TextBox { Location = new Point(130, 122), Width = 180 };
            grp.Controls.Add(_txtVAmt);

            grp.Controls.Add(new Label { Text = "Narration:", Location = new Point(360, 125), AutoSize = true });
            _txtVNarr = new TextBox { Location = new Point(450, 122), Width = 260 };
            grp.Controls.Add(_txtVNarr);

            var btnPost = new Button { Text = "Post Voucher", Location = new Point(130, 170), Size = new Size(140, 36) };
            btnPost.Click += (_, _) =>
            {
                var drId = _db.GetLedgerId(_cmbVDr.Text);
                var crId = _db.GetLedgerId(_cmbVCr.Text);
                if (drId == null || crId == null || drId == crId) { MessageBox.Show("Select two different ledgers."); return; }
                if (!double.TryParse(_txtVAmt.Text, out double amt) || amt <= 0) { MessageBox.Show("Enter a positive amount."); return; }
                var vNo = _db.PostSimpleVoucher(_txtVDate.Text, _cmbVType.Text, drId.Value, crId.Value, amt, _txtVNarr.Text);
                _txtVAmt.Clear(); _txtVNarr.Clear();
                RefreshAll();
                MessageBox.Show($"Voucher {vNo} posted.");
            };
            grp.Controls.Add(btnPost);

            tab.Controls.Add(grp);
            return tab;
        }

        private TabPage BuildReportsTab()
        {
            var tab = new TabPage("Reports") { Padding = new Padding(10) };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 45 };

            var bDay = new Button { Text = "Day Book", Size = new Size(100, 32) };
            bDay.Click += (_, _) => { _dgvReport.DataSource = _db.GetDayBook(); _lblReportFooter.Text = "Day Book loaded."; };

            var bTb = new Button { Text = "Trial Balance", Size = new Size(110, 32) };
            bTb.Click += (_, _) =>
            {
                var (dt, dr, cr) = _db.GetTrialBalance();
                _dgvReport.DataSource = dt;
                _lblReportFooter.Text = $"Total Debit: ₹{dr:N2}   |   Total Credit: ₹{cr:N2}";
            };

            var bStock = new Button { Text = "Stock Summary", Size = new Size(120, 32) };
            bStock.Click += (_, _) =>
            {
                var list = _items.Select(i => new { i.Name, i.Hsn, i.Unit, i.StockQty, i.PurchaseRate, StockValue = Math.Round(i.StockQty * i.PurchaseRate, 2) }).ToList();
                _dgvReport.DataSource = list;
                _lblReportFooter.Text = $"Total Stock Value: ₹{list.Sum(x => x.StockValue):N2}";
            };

            _cmbRLedger = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(15, 6, 5, 0) };
            var bStmt = new Button { Text = "Ledger Statement", Size = new Size(130, 32) };
            bStmt.Click += (_, _) =>
            {
                var id = _db.GetLedgerId(_cmbRLedger.Text);
                if (id == null) return;
                var (dt, bal) = _db.GetLedgerStatement(id.Value);
                _dgvReport.DataSource = dt;
                _lblReportFooter.Text = $"Closing Balance: ₹{Math.Abs(bal):N2} {(bal >= 0 ? "Dr" : "Cr")}";
            };

            bar.Controls.AddRange(new Control[] { bDay, bTb, bStock, _cmbRLedger, bStmt });

            _lblReportFooter = new Label { Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
            _dgvReport = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToAddRows = false };

            tab.Controls.Add(_dgvReport);
            tab.Controls.Add(bar);
            tab.Controls.Add(_lblReportFooter);
            return tab;
        }

        private void RefreshAll()
        {
            _ledgers = _db.GetLedgers();
            _items = _db.GetItems();

            _dgvLedgers.DataSource = _ledgers;
            _dgvItems.DataSource = _items;

            var lNames = _ledgers.Select(x => x.Name).ToArray();
            var iNames = _items.Select(x => x.Name).ToArray();

            foreach (var cmb in new[] { _cmbBParty, _cmbVDr, _cmbVCr, _cmbRLedger })
            {
                cmb.Items.Clear();
                cmb.Items.AddRange(lNames);
                if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
            }
            _cmbBItem.Items.Clear();
            _cmbBItem.Items.AddRange(iNames);
            if (_cmbBItem.Items.Count > 0) _cmbBItem.SelectedIndex = 0;

            var (sales, purch) = _db.GetTotals();
            _lblSales.Text = sales.ToString("N2");
            _lblPurch.Text = purch.ToString("N2");
            _lblLedgers.Text = _ledgers.Count.ToString();
            _lblItems.Text = _items.Count.ToString();
        }
    }
}