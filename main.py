import os
import sqlite3
import webbrowser
from datetime import date
import tkinter as tk
from tkinter import ttk, messagebox

DB_NAME = "accounting.db"


class AccountingDB:
    def __init__(self, db_name=DB_NAME):
        self.conn = sqlite3.connect(db_name)
        self.conn.row_factory = sqlite3.Row
        self.create_tables()
        self.seed_defaults()

    def create_tables(self):
        cur = self.conn.cursor()
        cur.executescript("""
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
                total_amount REAL DEFAULT 0.0,
                FOREIGN KEY (party_ledger_id) REFERENCES ledgers(id)
            );

            CREATE TABLE IF NOT EXISTS voucher_entries (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                voucher_id INTEGER NOT NULL,
                ledger_id INTEGER NOT NULL,
                dr_amount REAL DEFAULT 0.0,
                cr_amount REAL DEFAULT 0.0,
                FOREIGN KEY (voucher_id) REFERENCES vouchers(id),
                FOREIGN KEY (ledger_id) REFERENCES ledgers(id)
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
                total_amt REAL NOT NULL,
                FOREIGN KEY (voucher_id) REFERENCES vouchers(id),
                FOREIGN KEY (item_id) REFERENCES items(id)
            );
        """)
        self.conn.commit()

    def seed_defaults(self):
        defaults = [
            ("Cash", "Cash-in-Hand", 0.0, "Dr", ""),
            ("Sales Account", "Sales Accounts", 0.0, "Cr", ""),
            ("Purchase Account", "Purchase Accounts", 0.0, "Dr", ""),
            ("CGST", "Duties & Taxes", 0.0, "Cr", ""),
            ("SGST", "Duties & Taxes", 0.0, "Cr", ""),
            ("IGST", "Duties & Taxes", 0.0, "Cr", ""),
            ("Capital Account", "Capital Account", 0.0, "Cr", ""),
        ]
        cur = self.conn.cursor()
        for name, grp, bal, btype, gstin in defaults:
            cur.execute(
                "INSERT OR IGNORE INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES (?, ?, ?, ?, ?)",
                (name, grp, bal, btype, gstin),
            )
        self.conn.commit()

    def get_ledger_id(self, name):
        row = self.conn.execute("SELECT id FROM ledgers WHERE name = ?", (name,)).fetchone()
        return row["id"] if row else None

    def get_all_ledgers(self):
        return self.conn.execute("SELECT * FROM ledgers ORDER BY name").fetchall()

    def add_ledger(self, name, group_name, opening_balance, balance_type, gstin):
        self.conn.execute(
            "INSERT INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES (?, ?, ?, ?, ?)",
            (name.strip(), group_name, float(opening_balance), balance_type, gstin.strip()),
        )
        self.conn.commit()

    def get_all_items(self):
        return self.conn.execute("SELECT * FROM items ORDER BY name").fetchall()

    def add_item(self, name, hsn, unit, gst_rate, sale_rate, purchase_rate, stock_qty):
        self.conn.execute(
            "INSERT INTO items (name, hsn, unit, gst_rate, sale_rate, purchase_rate, stock_qty) VALUES (?, ?, ?, ?, ?, ?, ?)",
            (name.strip(), hsn.strip(), unit.strip(), float(gst_rate), float(sale_rate), float(purchase_rate), float(stock_qty)),
        )
        self.conn.commit()

    def next_voucher_no(self, v_type):
        prefix = v_type[:3].upper()
        row = self.conn.execute("SELECT COUNT(*) as cnt FROM vouchers WHERE v_type = ?", (v_type,)).fetchone()
        return f"{prefix}-{row['cnt'] + 1:04d}"

    def post_simple_voucher(self, v_date, v_type, dr_ledger_id, cr_ledger_id, amount, narration):
        v_no = self.next_voucher_no(v_type)
        cur = self.conn.cursor()
        cur.execute(
            "INSERT INTO vouchers (v_date, v_type, v_no, party_ledger_id, narration, total_amount) VALUES (?, ?, ?, ?, ?, ?)",
            (v_date, v_type, v_no, dr_ledger_id, narration, amount),
        )
        v_id = cur.lastrowid
        cur.execute(
            "INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, ?, 0)",
            (v_id, dr_ledger_id, amount),
        )
        cur.execute(
            "INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, 0, ?)",
            (v_id, cr_ledger_id, amount),
        )
        self.conn.commit()
        return v_no

    def post_gst_invoice(self, v_date, v_type, party_ledger_id, tax_type, line_items, narration):
        """
        v_type: 'Sales' or 'Purchase'
        tax_type: 'Intra-State (CGST+SGST)' or 'Inter-State (IGST)'
        line_items: list of dicts {item_id, name, hsn, qty, rate, gst_rate, taxable, gst_amt, total}
        """
        v_no = self.next_voucher_no(v_type)
        total_taxable = sum(x["taxable"] for x in line_items)
        total_gst = sum(x["gst_amt"] for x in line_items)
        grand_total = round(total_taxable + total_gst, 2)

        cur = self.conn.cursor()
        cur.execute(
            "INSERT INTO vouchers (v_date, v_type, v_no, party_ledger_id, narration, total_amount) VALUES (?, ?, ?, ?, ?, ?)",
            (v_date, v_type, v_no, party_ledger_id, narration, grand_total),
        )
        v_id = cur.lastrowid

        # Save invoice items & update stock
        for item in line_items:
            cur.execute(
                """INSERT INTO invoice_items
                   (voucher_id, item_id, qty, rate, gst_rate, taxable_amt, gst_amt, total_amt)
                   VALUES (?, ?, ?, ?, ?, ?, ?, ?)""",
                (v_id, item["item_id"], item["qty"], item["rate"], item["gst_rate"], item["taxable"], item["gst_amt"], item["total"]),
            )
            if v_type == "Sales":
                cur.execute("UPDATE items SET stock_qty = stock_qty - ? WHERE id = ?", (item["qty"], item["item_id"]))
            else:
                cur.execute("UPDATE items SET stock_qty = stock_qty + ? WHERE id = ?", (item["qty"], item["item_id"]))

        sales_id = self.get_ledger_id("Sales Account")
        purchase_id = self.get_ledger_id("Purchase Account")
        cgst_id = self.get_ledger_id("CGST")
        sgst_id = self.get_ledger_id("SGST")
        igst_id = self.get_ledger_id("IGST")

        # Double-entry accounting postings
        if v_type == "Sales":
            # Dr Party, Cr Sales, Cr Tax
            cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, ?, 0)", (v_id, party_ledger_id, grand_total))
            cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, 0, ?)", (v_id, sales_id, round(total_taxable, 2)))
            if total_gst > 0:
                if "Intra-State" in tax_type:
                    half = round(total_gst / 2, 2)
                    cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, 0, ?)", (v_id, cgst_id, half))
                    cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, 0, ?)", (v_id, sgst_id, round(total_gst - half, 2)))
                else:
                    cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, 0, ?)", (v_id, igst_id, round(total_gst, 2)))
        else:
            # Dr Purchase, Dr Tax, Cr Party
            cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, ?, 0)", (v_id, purchase_id, round(total_taxable, 2)))
            if total_gst > 0:
                if "Intra-State" in tax_type:
                    half = round(total_gst / 2, 2)
                    cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, ?, 0)", (v_id, cgst_id, half))
                    cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, ?, 0)", (v_id, sgst_id, round(total_gst - half, 2)))
                else:
                    cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, ?, 0)", (v_id, igst_id, round(total_gst, 2)))
            cur.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?, ?, 0, ?)", (v_id, party_ledger_id, grand_total))

        self.conn.commit()
        return v_no, grand_total

    def get_daybook(self):
        return self.conn.execute("""
            SELECT v.v_date, v.v_no, v.v_type, l.name as party, v.total_amount, v.narration
            FROM vouchers v
            LEFT JOIN ledgers l ON v.party_ledger_id = l.id
            ORDER BY v.id DESC
        """).fetchall()

    def get_ledger_statement(self, ledger_id):
        ledger = self.conn.execute("SELECT * FROM ledgers WHERE id = ?", (ledger_id,)).fetchone()
        entries = self.conn.execute("""
            SELECT v.v_date, v.v_no, v.v_type, v.narration, e.dr_amount, e.cr_amount
            FROM voucher_entries e
            JOIN vouchers v ON e.voucher_id = v.id
            WHERE e.ledger_id = ?
            ORDER BY v.v_date, v.id
        """, (ledger_id,)).fetchall()
        return ledger, entries

    def get_trial_balance(self):
        ledgers = self.get_all_ledgers()
        result = []
        for l in ledgers:
            row = self.conn.execute(
                "SELECT COALESCE(SUM(dr_amount), 0) as dr, COALESCE(SUM(cr_amount), 0) as cr FROM voucher_entries WHERE ledger_id = ?",
                (l["id"],),
            ).fetchone()
            op_dr = l["opening_balance"] if l["balance_type"] == "Dr" else 0.0
            op_cr = l["opening_balance"] if l["balance_type"] == "Cr" else 0.0
            net = (op_dr + row["dr"]) - (op_cr + row["cr"])
            if abs(net) > 0.001:
                result.append({
                    "name": l["name"],
                    "group": l["group_name"],
                    "dr": round(net, 2) if net > 0 else 0.0,
                    "cr": round(-net, 2) if net < 0 else 0.0,
                })
        return result


class AccountingApp(tk.Tk):
    def __init__(self):
        super().__init__()
        self.title("LedgerPro Accounting")
        self.geometry("1120x680")
        self.db = AccountingDB()
        self.cart = []

        style = ttk.Style(self)
        style.theme_use("clam")

        self.notebook = ttk.Notebook(self)
        self.notebook.pack(fill="both", expand=True, padx=8, pady=8)

        self.build_dashboard_tab()
        self.build_ledgers_tab()
        self.build_inventory_tab()
        self.build_billing_tab()
        self.build_vouchers_tab()
        self.build_reports_tab()

        self.refresh_all()

    # ---------------- DASHBOARD ----------------
    def build_dashboard_tab(self):
        tab = ttk.Frame(self.notebook, padding=20)
        self.notebook.add(tab, text="Dashboard")

        ttk.Label(tab, text="Accounting & GST Inventory System", font=("Segoe UI", 18, "bold")).pack(anchor="w", pady=(0, 15))

        cards = ttk.Frame(tab)
        cards.pack(fill="x", pady=10)

        self.lbl_sales = self._make_card(cards, "Total Sales (₹)", "0.00", 0)
        self.lbl_purchases = self._make_card(cards, "Total Purchases (₹)", "0.00", 1)
        self.lbl_ledgers = self._make_card(cards, "Total Ledgers", "0", 2)
        self.lbl_items = self._make_card(cards, "Inventory Items", "0", 3)

        ttk.Button(tab, text="Refresh Dashboard", command=self.refresh_all).pack(anchor="w", pady=15)

    def _make_card(self, parent, title, value, col):
        frame = ttk.LabelFrame(parent, text=title, padding=15)
        frame.grid(row=0, column=col, padx=10, sticky="nsew")
        parent.columnconfigure(col, weight=1)
        lbl = ttk.Label(frame, text=value, font=("Segoe UI", 16, "bold"))
        lbl.pack()
        return lbl

    # ---------------- LEDGERS ----------------
    def build_ledgers_tab(self):
        tab = ttk.Frame(self.notebook, padding=10)
        self.notebook.add(tab, text="Ledgers (Masters)")

        form = ttk.LabelFrame(tab, text="Create New Ledger", padding=10)
        form.pack(fill="x", pady=(0, 10))

        ttk.Label(form, text="Ledger Name:").grid(row=0, column=0, sticky="w", padx=5, pady=4)
        self.ent_l_name = ttk.Entry(form, width=25)
        self.ent_l_name.grid(row=0, column=1, padx=5, pady=4)

        ttk.Label(form, text="Group:").grid(row=0, column=2, sticky="w", padx=5, pady=4)
        self.cmb_l_group = ttk.Combobox(form, width=22, state="readonly", values=[
            "Sundry Debtors", "Sundry Creditors", "Cash-in-Hand", "Bank Accounts",
            "Sales Accounts", "Purchase Accounts", "Direct Expenses", "Indirect Expenses",
            "Capital Account", "Duties & Taxes"
        ])
        self.cmb_l_group.set("Sundry Debtors")
        self.cmb_l_group.grid(row=0, column=3, padx=5, pady=4)

        ttk.Label(form, text="Opening Bal:").grid(row=0, column=4, sticky="w", padx=5, pady=4)
        self.ent_l_bal = ttk.Entry(form, width=12)
        self.ent_l_bal.insert(0, "0")
        self.ent_l_bal.grid(row=0, column=5, padx=5, pady=4)

        self.cmb_l_btype = ttk.Combobox(form, width=5, state="readonly", values=["Dr", "Cr"])
        self.cmb_l_btype.set("Dr")
        self.cmb_l_btype.grid(row=0, column=6, padx=5, pady=4)

        ttk.Label(form, text="GSTIN:").grid(row=1, column=0, sticky="w", padx=5, pady=4)
        self.ent_l_gstin = ttk.Entry(form, width=25)
        self.ent_l_gstin.grid(row=1, column=1, padx=5, pady=4)

        ttk.Button(form, text="Save Ledger", command=self.save_ledger).grid(row=1, column=2, padx=5, pady=4, sticky="w")

        cols = ("ID", "Name", "Group", "Opening Bal", "Type", "GSTIN")
        self.tree_ledgers = ttk.Treeview(tab, columns=cols, show="headings", height=18)
        for c in cols:
            self.tree_ledgers.heading(c, text=c)
            self.tree_ledgers.column(c, width=130)
        self.tree_ledgers.pack(fill="both", expand=True)

    def save_ledger(self):
        name = self.ent_l_name.get().strip()
        if not name:
            messagebox.showwarning("Missing", "Ledger name is required.")
            return
        try:
            self.db.add_ledger(name, self.cmb_l_group.get(), float(self.ent_l_bal.get() or 0), self.cmb_l_btype.get(), self.ent_l_gstin.get())
            self.ent_l_name.delete(0, tk.END)
            self.ent_l_bal.delete(0, tk.END)
            self.ent_l_bal.insert(0, "0")
            self.ent_l_gstin.delete(0, tk.END)
            self.refresh_all()
        except sqlite3.IntegrityError:
            messagebox.showerror("Duplicate", "A ledger with this name already exists.")
        except ValueError:
            messagebox.showerror("Invalid", "Opening balance must be a number.")

    # ---------------- INVENTORY ----------------
    def build_inventory_tab(self):
        tab = ttk.Frame(self.notebook, padding=10)
        self.notebook.add(tab, text="Inventory / Stock")

        form = ttk.LabelFrame(tab, text="Add Stock Item", padding=10)
        form.pack(fill="x", pady=(0, 10))

        ttk.Label(form, text="Item Name:").grid(row=0, column=0, padx=5, pady=4, sticky="w")
        self.ent_i_name = ttk.Entry(form, width=22)
        self.ent_i_name.grid(row=0, column=1, padx=5, pady=4)

        ttk.Label(form, text="HSN:").grid(row=0, column=2, padx=5, pady=4, sticky="w")
        self.ent_i_hsn = ttk.Entry(form, width=12)
        self.ent_i_hsn.grid(row=0, column=3, padx=5, pady=4)

        ttk.Label(form, text="Unit:").grid(row=0, column=4, padx=5, pady=4, sticky="w")
        self.ent_i_unit = ttk.Entry(form, width=8)
        self.ent_i_unit.insert(0, "PCS")
        self.ent_i_unit.grid(row=0, column=5, padx=5, pady=4)

        ttk.Label(form, text="GST %:").grid(row=0, column=6, padx=5, pady=4, sticky="w")
        self.cmb_i_gst = ttk.Combobox(form, width=6, values=["0", "5", "12", "18", "28"])
        self.cmb_i_gst.set("18")
        self.cmb_i_gst.grid(row=0, column=7, padx=5, pady=4)

        ttk.Label(form, text="Sale Rate:").grid(row=1, column=0, padx=5, pady=4, sticky="w")
        self.ent_i_srate = ttk.Entry(form, width=12)
        self.ent_i_srate.insert(0, "0")
        self.ent_i_srate.grid(row=1, column=1, padx=5, pady=4, sticky="w")

        ttk.Label(form, text="Purchase Rate:").grid(row=1, column=2, padx=5, pady=4, sticky="w")
        self.ent_i_prate = ttk.Entry(form, width=12)
        self.ent_i_prate.insert(0, "0")
        self.ent_i_prate.grid(row=1, column=3, padx=5, pady=4)

        ttk.Label(form, text="Opening Qty:").grid(row=1, column=4, padx=5, pady=4, sticky="w")
        self.ent_i_qty = ttk.Entry(form, width=10)
        self.ent_i_qty.insert(0, "0")
        self.ent_i_qty.grid(row=1, column=5, padx=5, pady=4)

        ttk.Button(form, text="Save Item", command=self.save_item).grid(row=1, column=6, columnspan=2, padx=5, pady=4)

        cols = ("ID", "Name", "HSN", "Unit", "GST %", "Sale Rate", "Purchase Rate", "Stock Qty")
        self.tree_items = ttk.Treeview(tab, columns=cols, show="headings", height=18)
        for c in cols:
            self.tree_items.heading(c, text=c)
            self.tree_items.column(c, width=110)
        self.tree_items.pack(fill="both", expand=True)

    def save_item(self):
        name = self.ent_i_name.get().strip()
        if not name:
            messagebox.showwarning("Missing", "Item name is required.")
            return
        try:
            self.db.add_item(
                name, self.ent_i_hsn.get(), self.ent_i_unit.get(),
                float(self.cmb_i_gst.get() or 0), float(self.ent_i_srate.get() or 0),
                float(self.ent_i_prate.get() or 0), float(self.ent_i_qty.get() or 0)
            )
            self.ent_i_name.delete(0, tk.END)
            self.ent_i_hsn.delete(0, tk.END)
            self.refresh_all()
        except sqlite3.IntegrityError:
            messagebox.showerror("Duplicate", "Item already exists.")
        except ValueError:
            messagebox.showerror("Invalid", "Rates, GST %, and Quantity must be numeric.")

    # ---------------- GST BILLING ----------------
    def build_billing_tab(self):
        tab = ttk.Frame(self.notebook, padding=10)
        self.notebook.add(tab, text="GST Billing (Sales/Purchase)")

        top = ttk.LabelFrame(tab, text="Invoice Header", padding=8)
        top.pack(fill="x", pady=(0, 8))

        ttk.Label(top, text="Type:").grid(row=0, column=0, padx=5)
        self.cmb_b_type = ttk.Combobox(top, width=10, state="readonly", values=["Sales", "Purchase"])
        self.cmb_b_type.set("Sales")
        self.cmb_b_type.grid(row=0, column=1, padx=5)

        ttk.Label(top, text="Date:").grid(row=0, column=2, padx=5)
        self.ent_b_date = ttk.Entry(top, width=12)
        self.ent_b_date.insert(0, date.today().isoformat())
        self.ent_b_date.grid(row=0, column=3, padx=5)

        ttk.Label(top, text="Party Ledger:").grid(row=0, column=4, padx=5)
        self.cmb_b_party = ttk.Combobox(top, width=25, state="readonly")
        self.cmb_b_party.grid(row=0, column=5, padx=5)

        ttk.Label(top, text="Tax Type:").grid(row=0, column=6, padx=5)
        self.cmb_b_tax = ttk.Combobox(top, width=22, state="readonly", values=["Intra-State (CGST+SGST)", "Inter-State (IGST)"])
        self.cmb_b_tax.set("Intra-State (CGST+SGST)")
        self.cmb_b_tax.grid(row=0, column=7, padx=5)

        add_frame = ttk.LabelFrame(tab, text="Add Line Item", padding=8)
        add_frame.pack(fill="x", pady=(0, 8))

        ttk.Label(add_frame, text="Item:").grid(row=0, column=0, padx=5)
        self.cmb_b_item = ttk.Combobox(add_frame, width=25, state="readonly")
        self.cmb_b_item.grid(row=0, column=1, padx=5)
        self.cmb_b_item.bind("<<ComboboxSelected>>", self.on_bill_item_select)

        ttk.Label(add_frame, text="Qty:").grid(row=0, column=2, padx=5)
        self.ent_b_qty = ttk.Entry(add_frame, width=8)
        self.ent_b_qty.insert(0, "1")
        self.ent_b_qty.grid(row=0, column=3, padx=5)

        ttk.Label(add_frame, text="Rate:").grid(row=0, column=4, padx=5)
        self.ent_b_rate = ttk.Entry(add_frame, width=10)
        self.ent_b_rate.grid(row=0, column=5, padx=5)

        ttk.Button(add_frame, text="Add to Bill", command=self.add_to_cart).grid(row=0, column=6, padx=8)
        ttk.Button(add_frame, text="Clear Bill", command=self.clear_cart).grid(row=0, column=7, padx=4)

        cols = ("Item", "HSN", "Qty", "Rate", "Taxable", "GST %", "GST Amt", "Total")
        self.tree_cart = ttk.Treeview(tab, columns=cols, show="headings", height=12)
        for c in cols:
            self.tree_cart.heading(c, text=c)
            self.tree_cart.column(c, width=110)
        self.tree_cart.pack(fill="both", expand=True)

        bottom = ttk.Frame(tab, padding=8)
        bottom.pack(fill="x")
        self.lbl_bill_total = ttk.Label(bottom, text="Grand Total: ₹0.00", font=("Segoe UI", 13, "bold"))
        self.lbl_bill_total.pack(side="left")

        ttk.Button(bottom, text="Save & Print Invoice", command=self.save_invoice).pack(side="right", padx=5)

    def on_bill_item_select(self, _event=None):
        item_name = self.cmb_b_item.get()
        for it in self.items_cache:
            if it["name"] == item_name:
                rate = it["sale_rate"] if self.cmb_b_type.get() == "Sales" else it["purchase_rate"]
                self.ent_b_rate.delete(0, tk.END)
                self.ent_b_rate.insert(0, str(rate))
                break

    def add_to_cart(self):
        item_name = self.cmb_b_item.get()
        item = next((i for i in self.items_cache if i["name"] == item_name), None)
        if not item:
            messagebox.showwarning("Select Item", "Please select an item.")
            return
        try:
            qty = float(self.ent_b_qty.get())
            rate = float(self.ent_b_rate.get())
        except ValueError:
            messagebox.showerror("Invalid", "Quantity and Rate must be numbers.")
            return

        taxable = round(qty * rate, 2)
        gst_rate = item["gst_rate"]
        gst_amt = round(taxable * gst_rate / 100.0, 2)
        total = round(taxable + gst_amt, 2)

        row = {
            "item_id": item["id"], "name": item["name"], "hsn": item["hsn"],
            "qty": qty, "rate": rate, "gst_rate": gst_rate,
            "taxable": taxable, "gst_amt": gst_amt, "total": total
        }
        self.cart.append(row)
        self.tree_cart.insert("", tk.END, values=(row["name"], row["hsn"], qty, rate, taxable, gst_rate, gst_amt, total))
        grand = sum(x["total"] for x in self.cart)
        self.lbl_bill_total.config(text=f"Grand Total: ₹{grand:,.2f}")

    def clear_cart(self):
        self.cart.clear()
        for row in self.tree_cart.get_children():
            self.tree_cart.delete(row)
        self.lbl_bill_total.config(text="Grand Total: ₹0.00")

    def save_invoice(self):
        if not self.cart:
            messagebox.showwarning("Empty", "Add at least one item to the bill.")
            return
        party_name = self.cmb_b_party.get()
        party_id = self.db.get_ledger_id(party_name)
        if not party_id:
            messagebox.showwarning("Party Required", "Please select a Party Ledger.")
            return

        v_date = self.ent_b_date.get().strip() or date.today().isoformat()
        v_type = self.cmb_b_type.get()
        tax_type = self.cmb_b_tax.get()

        v_no, grand = self.db.post_gst_invoice(v_date, v_type, party_id, tax_type, self.cart, f"{v_type} Invoice to {party_name}")
        self.generate_html_invoice(v_no, v_date, v_type, party_name, tax_type, self.cart, grand)
        self.clear_cart()
        self.refresh_all()
        messagebox.showinfo("Saved", f"{v_type} Invoice {v_no} saved (₹{grand:,.2f}).")

    def generate_html_invoice(self, v_no, v_date, v_type, party_name, tax_type, items, grand_total):
        rows_html = "".join(
            f"<tr><td>{i+1}</td><td>{x['name']}</td><td>{x['hsn']}</td><td>{x['qty']}</td>"
            f"<td>{x['rate']:.2f}</td><td>{x['taxable']:.2f}</td><td>{x['gst_rate']}%</td>"
            f"<td>{x['gst_amt']:.2f}</td><td>{x['total']:.2f}</td></tr>"
            for i, x in enumerate(items)
        )
        html = f"""<!DOCTYPE html>
<html><head><meta charset="utf-8"><title>{v_no}</title>
<style>body{{font-family:Arial,sans-serif;margin:30px;}} table{{width:100%;border-collapse:collapse;margin-top:15px;}}
th,td{{border:1px solid #333;padding:6px;text-align:right;}} th:nth-child(2),td:nth-child(2){{text-align:left;}}</style>
</head><body>
<h2>GST {v_type.upper()} INVOICE</h2>
<p><b>Invoice No:</b> {v_no} &nbsp;|&nbsp; <b>Date:</b> {v_date} &nbsp;|&nbsp; <b>Party:</b> {party_name} &nbsp;|&nbsp; <b>Tax:</b> {tax_type}</p>
<table><tr><th>#</th><th>Item</th><th>HSN</th><th>Qty</th><th>Rate</th><th>Taxable</th><th>GST%</th><th>GST Amt</th><th>Total</th></tr>
{rows_html}
</table>
<h3 style="text-align:right;">Grand Total: ₹{grand_total:,.2f}</h3>
<script>window.print();</script>
</body></html>"""
        filepath = os.path.abspath(f"invoice_{v_no}.html")
        with open(filepath, "w", encoding="utf-8") as f:
            f.write(html)
        webbrowser.open(f"file://{filepath}")

    # ---------------- VOUCHERS ----------------
    def build_vouchers_tab(self):
        tab = ttk.Frame(self.notebook, padding=15)
        self.notebook.add(tab, text="Vouchers (Dr/Cr)")

        form = ttk.LabelFrame(tab, text="Post Accounting Voucher", padding=15)
        form.pack(fill="x")

        ttk.Label(form, text="Voucher Type:").grid(row=0, column=0, sticky="w", padx=5, pady=6)
        self.cmb_v_type = ttk.Combobox(form, width=18, state="readonly", values=["Receipt", "Payment", "Contra", "Journal"])
        self.cmb_v_type.set("Receipt")
        self.cmb_v_type.grid(row=0, column=1, padx=5, pady=6)

        ttk.Label(form, text="Date:").grid(row=0, column=2, sticky="w", padx=5, pady=6)
        self.ent_v_date = ttk.Entry(form, width=15)
        self.ent_v_date.insert(0, date.today().isoformat())
        self.ent_v_date.grid(row=0, column=3, padx=5, pady=6)

        ttk.Label(form, text="Debit (Dr) Ledger:").grid(row=1, column=0, sticky="w", padx=5, pady=6)
        self.cmb_v_dr = ttk.Combobox(form, width=25, state="readonly")
        self.cmb_v_dr.grid(row=1, column=1, padx=5, pady=6)

        ttk.Label(form, text="Credit (Cr) Ledger:").grid(row=1, column=2, sticky="w", padx=5, pady=6)
        self.cmb_v_cr = ttk.Combobox(form, width=25, state="readonly")
        self.cmb_v_cr.grid(row=1, column=3, padx=5, pady=6)

        ttk.Label(form, text="Amount (₹):").grid(row=2, column=0, sticky="w", padx=5, pady=6)
        self.ent_v_amt = ttk.Entry(form, width=20)
        self.ent_v_amt.grid(row=2, column=1, padx=5, pady=6, sticky="w")

        ttk.Label(form, text="Narration:").grid(row=2, column=2, sticky="w", padx=5, pady=6)
        self.ent_v_narr = ttk.Entry(form, width=35)
        self.ent_v_narr.grid(row=2, column=3, padx=5, pady=6)

        ttk.Button(form, text="Post Voucher", command=self.post_voucher).grid(row=3, column=1, pady=12, sticky="w")

    def post_voucher(self):
        dr_id = self.db.get_ledger_id(self.cmb_v_dr.get())
        cr_id = self.db.get_ledger_id(self.cmb_v_cr.get())
        if not dr_id or not cr_id or dr_id == cr_id:
            messagebox.showwarning("Invalid Ledgers", "Select two different Debit and Credit ledgers.")
            return
        try:
            amt = float(self.ent_v_amt.get())
            if amt <= 0:
                raise ValueError
        except ValueError:
            messagebox.showerror("Invalid Amount", "Enter a positive numeric amount.")
            return

        v_no = self.db.post_simple_voucher(
            self.ent_v_date.get().strip() or date.today().isoformat(),
            self.cmb_v_type.get(), dr_id, cr_id, amt, self.ent_v_narr.get().strip()
        )
        self.ent_v_amt.delete(0, tk.END)
        self.ent_v_narr.delete(0, tk.END)
        self.refresh_all()
        messagebox.showinfo("Posted", f"Voucher {v_no} posted successfully.")

    # ---------------- REPORTS ----------------
    def build_reports_tab(self):
        tab = ttk.Frame(self.notebook, padding=10)
        self.notebook.add(tab, text="Reports")

        bar = ttk.Frame(tab)
        bar.pack(fill="x", pady=(0, 8))

        ttk.Button(bar, text="Day Book", command=self.show_daybook).pack(side="left", padx=4)
        ttk.Button(bar, text="Trial Balance", command=self.show_trial_balance).pack(side="left", padx=4)
        ttk.Button(bar, text="Stock Summary", command=self.show_stock_summary).pack(side="left", padx=4)

        ttk.Label(bar, text="  |  Ledger Statement:").pack(side="left", padx=4)
        self.cmb_r_ledger = ttk.Combobox(bar, width=24, state="readonly")
        self.cmb_r_ledger.pack(side="left", padx=4)
        ttk.Button(bar, text="View Statement", command=self.show_ledger_statement).pack(side="left", padx=4)

        self.tree_report = ttk.Treeview(tab, show="headings", height=20)
        self.tree_report.pack(fill="both", expand=True)

        self.lbl_report_footer = ttk.Label(tab, text="", font=("Segoe UI", 10, "bold"))
        self.lbl_report_footer.pack(anchor="e", pady=6)

    def _setup_report_cols(self, cols):
        self.tree_report.delete(*self.tree_report.get_children())
        self.tree_report["columns"] = cols
        for c in cols:
            self.tree_report.heading(c, text=c)
            self.tree_report.column(c, width=140)

    def show_daybook(self):
        self._setup_report_cols(("Date", "Voucher No", "Type", "Party", "Amount", "Narration"))
        rows = self.db.get_daybook()
        for r in rows:
            self.tree_report.insert("", tk.END, values=(r["v_date"], r["v_no"], r["v_type"], r["party"] or "-", f"{r['total_amount']:.2f}", r["narration"]))
        self.lbl_report_footer.config(text=f"Total Vouchers: {len(rows)}")

    def show_trial_balance(self):
        self._setup_report_cols(("Ledger Name", "Group", "Debit (₹)", "Credit (₹)"))
        rows = self.db.get_trial_balance()
        tot_dr = sum(r["dr"] for r in rows)
        tot_cr = sum(r["cr"] for r in rows)
        for r in rows:
            self.tree_report.insert("", tk.END, values=(r["name"], r["group"], f"{r['dr']:.2f}" if r["dr"] else "", f"{r['cr']:.2f}" if r["cr"] else ""))
        self.lbl_report_footer.config(text=f"Total Debit: ₹{tot_dr:,.2f}   |   Total Credit: ₹{tot_cr:,.2f}")

    def show_stock_summary(self):
        self._setup_report_cols(("Item Name", "HSN", "Unit", "Stock Qty", "Purchase Rate", "Stock Value (₹)"))
        items = self.db.get_all_items()
        tot_val = 0.0
        for it in items:
            val = it["stock_qty"] * it["purchase_rate"]
            tot_val += val
            self.tree_report.insert("", tk.END, values=(it["name"], it["hsn"], it["unit"], it["stock_qty"], f"{it['purchase_rate']:.2f}", f"{val:.2f}"))
        self.lbl_report_footer.config(text=f"Total Inventory Value: ₹{tot_val:,.2f}")

    def show_ledger_statement(self):
        l_id = self.db.get_ledger_id(self.cmb_r_ledger.get())
        if not l_id:
            return
        ledger, entries = self.db.get_ledger_statement(l_id)
        self._setup_report_cols(("Date", "Voucher No", "Type", "Narration", "Debit (₹)", "Credit (₹)"))
        bal = ledger["opening_balance"] if ledger["balance_type"] == "Dr" else -ledger["opening_balance"]
        self.tree_report.insert("", tk.END, values=("-", "-", "Opening", "Opening Balance", f"{ledger['opening_balance']:.2f}" if bal >= 0 else "", f"{ledger['opening_balance']:.2f}" if bal < 0 else ""))
        for e in entries:
            bal += e["dr_amount"] - e["cr_amount"]
            self.tree_report.insert("", tk.END, values=(e["v_date"], e["v_no"], e["v_type"], e["narration"], f"{e['dr_amount']:.2f}" if e["dr_amount"] else "", f"{e['cr_amount']:.2f}" if e["cr_amount"] else ""))
        side = "Dr" if bal >= 0 else "Cr"
        self.lbl_report_footer.config(text=f"Closing Balance: ₹{abs(bal):,.2f} {side}")

    # ---------------- REFRESH ----------------
    def refresh_all(self):
        self.ledgers_cache = self.db.get_all_ledgers()
        self.items_cache = self.db.get_all_items()

        ledger_names = [l["name"] for l in self.ledgers_cache]
        item_names = [i["name"] for i in self.items_cache]

        for cmb in (self.cmb_b_party, self.cmb_v_dr, self.cmb_v_cr, self.cmb_r_ledger):
            cmb["values"] = ledger_names
        self.cmb_b_item["values"] = item_names

        self.tree_ledgers.delete(*self.tree_ledgers.get_children())
        for l in self.ledgers_cache:
            self.tree_ledgers.insert("", tk.END, values=(l["id"], l["name"], l["group_name"], f"{l['opening_balance']:.2f}", l["balance_type"], l["gstin"]))

        self.tree_items.delete(*self.tree_items.get_children())
        for i in self.items_cache:
            self.tree_items.insert("", tk.END, values=(i["id"], i["name"], i["hsn"], i["unit"], i["gst_rate"], f"{i['sale_rate']:.2f}", f"{i['purchase_rate']:.2f}", i["stock_qty"]))

        sales_tot = self.db.conn.execute("SELECT COALESCE(SUM(total_amount),0) FROM vouchers WHERE v_type='Sales'").fetchone()[0]
        purch_tot = self.db.conn.execute("SELECT COALESCE(SUM(total_amount),0) FROM vouchers WHERE v_type='Purchase'").fetchone()[0]
        self.lbl_sales.config(text=f"{sales_tot:,.2f}")
        self.lbl_purchases.config(text=f"{purch_tot:,.2f}")
        self.lbl_ledgers.config(text=str(len(self.ledgers_cache)))
        self.lbl_items.config(text=str(len(self.items_cache)))


if __name__ == "__main__":
    app = AccountingApp()
    app.mainloop()
