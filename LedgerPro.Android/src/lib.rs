use chrono::Local;
use eframe::egui::{self, Color32, FontId, Frame, Margin, RichText, Rounding, Stroke, TextStyle, Vec2};
use rusqlite::{params, Connection};
use std::path::PathBuf;

const BG_CANVAS: Color32 = Color32::from_rgb(11, 14, 20);
const BG_BAR: Color32 = Color32::from_rgb(16, 21, 31);
const BG_CARD: Color32 = Color32::from_rgb(23, 30, 43);
const BG_INPUT: Color32 = Color32::from_rgb(32, 41, 58);
const BORDER: Color32 = Color32::from_rgb(46, 58, 80);

const TXT_MAIN: Color32 = Color32::from_rgb(241, 245, 249);
const TXT_MUTED: Color32 = Color32::from_rgb(148, 163, 184);

const EMERALD: Color32 = Color32::from_rgb(16, 185, 129);
const AMBER: Color32 = Color32::from_rgb(245, 158, 11);
const SKY: Color32 = Color32::from_rgb(56, 189, 248);
const CRIMSON: Color32 = Color32::from_rgb(244, 63, 94);

#[derive(PartialEq, Clone, Copy)]
enum Tab {
    Home,
    Bill,
    Vouch,
    Books,
    Masters,
}

#[derive(PartialEq, Clone, Copy)]
enum BookView {
    DayBook,
    TrialBalance,
    ProfitLoss,
    Stock,
}

#[derive(PartialEq, Clone, Copy)]
enum MasterView {
    Ledgers,
    Inventory,
}

#[derive(Clone)]
struct Ledger {
    id: i64,
    name: String,
    group_name: String,
    opening_balance: f64,
    balance_type: String,
    gstin: String,
}

#[derive(Clone)]
struct Item {
    id: i64,
    name: String,
    hsn: String,
    unit: String,
    gst_rate: f64,
    sale_rate: f64,
    purchase_rate: f64,
    stock_qty: f64,
}

#[derive(Clone)]
struct CartItem {
    item_id: i64,
    name: String,
    qty: f64,
    rate: f64,
    gst_rate: f64,
    taxable: f64,
    gst_amt: f64,
    total: f64,
}

struct VoucherRow {
    v_date: String,
    v_no: String,
    v_type: String,
    party: String,
    amount: f64,
    narration: String,
}

struct LedgerProApp {
    conn: Connection,
    tab: Tab,
    book_view: BookView,
    master_view: MasterView,
    show_master_form: bool,
    toast: String,

    ledgers: Vec<Ledger>,
    items: Vec<Item>,
    recent_vouchers: Vec<VoucherRow>,

    // Ledger form
    l_name: String,
    l_group_idx: usize,
    l_bal: String,
    l_btype: String,
    l_gstin: String,

    // Item form
    i_name: String,
    i_hsn: String,
    i_unit: String,
    i_gst: String,
    i_srate: String,
    i_prate: String,
    i_qty: String,

    // Billing form
    b_type: String,
    b_party_idx: usize,
    b_intra_state: bool,
    b_item_idx: usize,
    b_qty: String,
    b_rate: String,
    cart: Vec<CartItem>,

    // Voucher form
    v_type: String,
    v_dr_idx: usize,
    v_cr_idx: usize,
    v_amt: String,
    v_narr: String,
}

const GROUPS: [&str; 10] = [
    "Sundry Debtors",
    "Sundry Creditors",
    "Cash-in-Hand",
    "Bank Accounts",
    "Sales Accounts",
    "Purchase Accounts",
    "Direct Expenses",
    "Indirect Expenses",
    "Capital Account",
    "Duties & Taxes",
];

impl LedgerProApp {
    fn new(cc: &eframe::CreationContext<'_>, db_path: PathBuf) -> Self {
        apply_mobile_theme(&cc.egui_ctx);

        let conn = Connection::open(db_path).expect("Failed to open SQLite DB");
        conn.execute_batch(
            "CREATE TABLE IF NOT EXISTS ledgers (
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
            );",
        )
        .unwrap();

        for (n, g, t) in [
            ("Cash", "Cash-in-Hand", "Dr"),
            ("Bank Account", "Bank Accounts", "Dr"),
            ("Sales Account", "Sales Accounts", "Cr"),
            ("Purchase Account", "Purchase Accounts", "Dr"),
            ("CGST", "Duties & Taxes", "Cr"),
            ("SGST", "Duties & Taxes", "Cr"),
            ("IGST", "Duties & Taxes", "Cr"),
        ] {
            let _ = conn.execute(
                "INSERT OR IGNORE INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES (?1, ?2, 0.0, ?3, '')",
                params![n, g, t],
            );
        }

        let mut app = Self {
            conn,
            tab: Tab::Home,
            book_view: BookView::DayBook,
            master_view: MasterView::Ledgers,
            show_master_form: false,
            toast: "SQLite Engine Ready".into(),
            ledgers: vec![],
            items: vec![],
            recent_vouchers: vec![],
            l_name: String::new(),
            l_group_idx: 0,
            l_bal: "0".into(),
            l_btype: "Dr".into(),
            l_gstin: String::new(),
            i_name: String::new(),
            i_hsn: String::new(),
            i_unit: "PCS".into(),
            i_gst: "18".into(),
            i_srate: "0".into(),
            i_prate: "0".into(),
            i_qty: "0".into(),
            b_type: "Sales".into(),
            b_party_idx: 0,
            b_intra_state: true,
            b_item_idx: 0,
            b_qty: "1".into(),
            b_rate: "0".into(),
            cart: vec![],
            v_type: "Receipt".into(),
            v_dr_idx: 0,
            v_cr_idx: 1,
            v_amt: String::new(),
            v_narr: String::new(),
        };
        app.refresh();
        app
    }

    fn refresh(&mut self) {
        self.ledgers.clear();
        if let Ok(mut stmt) = self.conn.prepare(
            "SELECT id, name, group_name, opening_balance, balance_type, gstin FROM ledgers ORDER BY name",
        ) {
            if let Ok(rows) = stmt.query_map([], |r| {
                Ok(Ledger {
                    id: r.get(0)?,
                    name: r.get(1)?,
                    group_name: r.get(2)?,
                    opening_balance: r.get(3)?,
                    balance_type: r.get(4)?,
                    gstin: r.get(5)?,
                })
            }) {
                self.ledgers.extend(rows.flatten());
            }
        }

        self.items.clear();
        if let Ok(mut stmt) = self.conn.prepare(
            "SELECT id, name, hsn, unit, gst_rate, sale_rate, purchase_rate, stock_qty FROM items ORDER BY name",
        ) {
            if let Ok(rows) = stmt.query_map([], |r| {
                Ok(Item {
                    id: r.get(0)?,
                    name: r.get(1)?,
                    hsn: r.get(2)?,
                    unit: r.get(3)?,
                    gst_rate: r.get(4)?,
                    sale_rate: r.get(5)?,
                    purchase_rate: r.get(6)?,
                    stock_qty: r.get(7)?,
                })
            }) {
                self.items.extend(rows.flatten());
            }
        }

        self.recent_vouchers.clear();
        if let Ok(mut stmt) = self.conn.prepare(
            "SELECT v.v_date, v.v_no, v.v_type, COALESCE(l.name, '-'), v.total_amount, v.narration
             FROM vouchers v LEFT JOIN ledgers l ON v.party_ledger_id = l.id
             ORDER BY v.id DESC LIMIT 30",
        ) {
            if let Ok(rows) = stmt.query_map([], |r| {
                Ok(VoucherRow {
                    v_date: r.get(0)?,
                    v_no: r.get(1)?,
                    v_type: r.get(2)?,
                    party: r.get(3)?,
                    amount: r.get(4)?,
                    narration: r.get(5)?,
                })
            }) {
                self.recent_vouchers.extend(rows.flatten());
            }
        }
    }

    fn ledger_id(&self, name: &str) -> Option<i64> {
        self.ledgers.iter().find(|l| l.name == name).map(|l| l.id)
    }

    fn ledger_net(&self, l: &Ledger) -> f64 {
        let (dr, cr): (f64, f64) = self
            .conn
            .query_row(
                "SELECT COALESCE(SUM(dr_amount),0), COALESCE(SUM(cr_amount),0) FROM voucher_entries WHERE ledger_id = ?1",
                params![l.id],
                |r| Ok((r.get(0)?, r.get(1)?)),
            )
            .unwrap_or((0.0, 0.0));
        let op_dr = if l.balance_type == "Dr" { l.opening_balance } else { 0.0 };
        let op_cr = if l.balance_type == "Cr" { l.opening_balance } else { 0.0 };
        (op_dr + dr) - (op_cr + cr)
    }

    fn next_v_no(&self, v_type: &str) -> String {
        let cnt: i64 = self
            .conn
            .query_row("SELECT COUNT(*) FROM vouchers WHERE v_type = ?1", params![v_type], |r| r.get(0))
            .unwrap_or(0);
        let p = &v_type[..3.min(v_type.len())].to_uppercase();
        format!("{}-{:04}", p, cnt + 1)
    }

    fn total_by_type(&self, v_type: &str) -> f64 {
        self.conn
            .query_row(
                "SELECT COALESCE(SUM(total_amount),0.0) FROM vouchers WHERE v_type = ?1",
                params![v_type],
                |r| r.get(0),
            )
            .unwrap_or(0.0)
    }

    fn ui_home(&mut self, ui: &mut egui::Ui) {
        let sales = self.total_by_type("Sales");
        let purch = self.total_by_type("Purchase");
        let stock_val: f64 = self.items.iter().map(|i| i.stock_qty.max(0.0) * i.purchase_rate).sum();
        let cash_bank: f64 = self
            .ledgers
            .iter()
            .filter(|l| l.group_name == "Cash-in-Hand" || l.group_name == "Bank Accounts")
            .map(|l| self.ledger_net(l))
            .sum();

        ui.columns(2, |cols| {
            kpi_card(&mut cols[0], "SALES", &format!("₹{:.0}", sales), EMERALD);
            kpi_card(&mut cols[1], "PURCHASES", &format!("₹{:.0}", purch), AMBER);
        });
        ui.add_space(10.0);
        ui.columns(2, |cols| {
            kpi_card(&mut cols[0], "CASH & BANK", &format!("₹{:.0}", cash_bank), SKY);
            kpi_card(&mut cols[1], "STOCK VALUE", &format!("₹{:.0}", stock_val), CRIMSON);
        });

        ui.add_space(14.0);
        ui.columns(2, |cols| {
            if primary_btn(&mut cols[0], "+ GST Sale", EMERALD) {
                self.b_type = "Sales".into();
                self.tab = Tab::Bill;
            }
            if primary_btn(&mut cols[1], "+ Voucher", AMBER) {
                self.tab = Tab::Vouch;
            }
        });

        ui.add_space(18.0);
        ui.label(RichText::new("RECENT ACTIVITY").size(13.0).strong().color(TXT_MUTED));
        ui.add_space(6.0);

        if self.recent_vouchers.is_empty() {
            card_frame().show(ui, |ui| {
                ui.label(RichText::new("No vouchers yet. Tap '+ GST Sale' to create your first invoice.").color(TXT_MUTED));
            });
        } else {
            for v in self.recent_vouchers.iter().take(10) {
                voucher_card(ui, v);
                ui.add_space(8.0);
            }
        }
    }

    fn ui_billing(&mut self, ui: &mut egui::Ui) {
        card_frame().show(ui, |ui| {
            ui.columns(2, |cols| {
                if pill_toggle(&mut cols[0], "SALES", self.b_type == "Sales", EMERALD) {
                    self.b_type = "Sales".into();
                }
                if pill_toggle(&mut cols[1], "PURCHASE", self.b_type == "Purchase", AMBER) {
                    self.b_type = "Purchase".into();
                }
            });
            ui.add_space(8.0);
            ui.columns(2, |cols| {
                if pill_toggle(&mut cols[0], "CGST + SGST", self.b_intra_state, SKY) {
                    self.b_intra_state = true;
                }
                if pill_toggle(&mut cols[1], "IGST", !self.b_intra_state, SKY) {
                    self.b_intra_state = false;
                }
            });
            ui.add_space(10.0);

            if !self.ledgers.is_empty() {
                let idx = self.b_party_idx.min(self.ledgers.len() - 1);
                let sel = self.ledgers[idx].name.clone();
                ui.label(RichText::new("PARTY LEDGER").size(12.0).color(TXT_MUTED));
                egui::ComboBox::from_id_salt("bill_party")
                    .width(ui.available_width())
                    .selected_text(sel)
                    .show_ui(ui, |ui| {
                        for (i, l) in self.ledgers.iter().enumerate() {
                            ui.selectable_value(&mut self.b_party_idx, i, &l.name);
                        }
                    });
            }

            ui.add_space(10.0);
            if self.items.is_empty() {
                ui.label(RichText::new("Add items in 'Masters -> Inventory' first.").color(AMBER));
            } else {
                let idx = self.b_item_idx.min(self.items.len() - 1);
                let sel_item = self.items[idx].name.clone();
                ui.label(RichText::new("SELECT ITEM").size(12.0).color(TXT_MUTED));
                let prev_idx = self.b_item_idx;
                egui::ComboBox::from_id_salt("bill_item")
                    .width(ui.available_width())
                    .selected_text(sel_item)
                    .show_ui(ui, |ui| {
                        for (i, it) in self.items.iter().enumerate() {
                            ui.selectable_value(&mut self.b_item_idx, i, format!("{} (₹{:.0})", it.name, it.sale_rate));
                        }
                    });
                if self.b_item_idx != prev_idx {
                    let it = &self.items[self.b_item_idx];
                    self.b_rate = format!("{}", if self.b_type == "Sales" { it.sale_rate } else { it.purchase_rate });
                }

                ui.add_space(8.0);
                ui.columns(2, |cols| {
                    cols[0].label(RichText::new("QTY").size(12.0).color(TXT_MUTED));
                    cols[0].add_sized([cols[0].available_width(), 40.0], egui::TextEdit::singleline(&mut self.b_qty));
                    cols[1].label(RichText::new("RATE (₹)").size(12.0).color(TXT_MUTED));
                    cols[1].add_sized([cols[1].available_width(), 40.0], egui::TextEdit::singleline(&mut self.b_rate));
                });

                ui.add_space(10.0);
                if primary_btn(ui, "+ Add Item to Bill", SKY) {
                    let it = self.items[self.b_item_idx.min(self.items.len() - 1)].clone();
                    let qty: f64 = self.b_qty.parse().unwrap_or(1.0);
                    let rate: f64 = self.b_rate.parse().unwrap_or(it.sale_rate);
                    if qty > 0.0 {
                        let taxable = qty * rate;
                        let gst_amt = taxable * it.gst_rate / 100.0;
                        self.cart.push(CartItem {
                            item_id: it.id,
                            name: it.name,
                            qty,
                            rate,
                            gst_rate: it.gst_rate,
                            taxable,
                            gst_amt,
                            total: taxable + gst_amt,
                        });
                    }
                }
            }
        });

        ui.add_space(12.0);
        let mut remove_idx: Option<usize> = None;
        for (idx, c) in self.cart.iter().enumerate() {
            card_frame().show(ui, |ui| {
                ui.horizontal(|ui| {
                    ui.vertical(|ui| {
                        ui.label(RichText::new(&c.name).strong().size(16.0));
                        ui.label(RichText::new(format!("{} x ₹{:.2}  •  GST {}%", c.qty, c.rate, c.gst_rate)).size(13.0).color(TXT_MUTED));
                    });
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        if ui.add_sized([36.0, 36.0], egui::Button::new(RichText::new("X").color(CRIMSON)).fill(BG_INPUT)).clicked() {
                            remove_idx = Some(idx);
                        }
                        ui.label(RichText::new(format!("₹{:.2}", c.total)).strong().color(EMERALD));
                    });
                });
            });
            ui.add_space(6.0);
        }
        if let Some(i) = remove_idx {
            self.cart.remove(i);
        }

        if !self.cart.is_empty() {
            let taxable: f64 = self.cart.iter().map(|c| c.taxable).sum();
            let gst: f64 = self.cart.iter().map(|c| c.gst_amt).sum();
            let grand = taxable + gst;

            ui.add_space(8.0);
            card_frame().show(ui, |ui| {
                ui.label(RichText::new(format!("Taxable: ₹{:.2}", taxable)).color(TXT_MUTED));
                if self.b_intra_state {
                    ui.label(RichText::new(format!("CGST: ₹{:.2}   |   SGST: ₹{:.2}", gst / 2.0, gst / 2.0)).color(AMBER));
                } else {
                    ui.label(RichText::new(format!("IGST: ₹{:.2}", gst)).color(AMBER));
                }
                ui.add_space(4.0);
                ui.label(RichText::new(format!("Grand Total: ₹{:.2}", grand)).size(22.0).strong().color(EMERALD));
                ui.add_space(10.0);
                if primary_btn(ui, "SAVE GST INVOICE", EMERALD) {
                    self.save_gst_invoice(taxable, gst, grand);
                }
            });
        }
    }

    fn save_gst_invoice(&mut self, total_taxable: f64, total_gst: f64, grand: f64) {
        if self.ledgers.is_empty() || self.cart.is_empty() {
            return;
        }
        let party = self.ledgers[self.b_party_idx.min(self.ledgers.len() - 1)].clone();
        let v_no = self.next_v_no(&self.b_type);
        let v_date = Local::now().format("%Y-%m-%d").to_string();

        let _ = self.conn.execute(
            "INSERT INTO vouchers (v_date, v_type, v_no, party_ledger_id, narration, total_amount) VALUES (?1,?2,?3,?4,?5,?6)",
            params![v_date, self.b_type, v_no, party.id, format!("{} Bill - {}", self.b_type, party.name), grand],
        );
        let v_id = self.conn.last_insert_rowid();

        for c in &self.cart {
            let sql = if self.b_type == "Sales" {
                "UPDATE items SET stock_qty = stock_qty - ?1 WHERE id = ?2"
            } else {
                "UPDATE items SET stock_qty = stock_qty + ?1 WHERE id = ?2"
            };
            let _ = self.conn.execute(sql, params![c.qty, c.item_id]);
        }

        let sales_id = self.ledger_id("Sales Account").unwrap_or(1);
        let purch_id = self.ledger_id("Purchase Account").unwrap_or(1);
        let cgst_id = self.ledger_id("CGST").unwrap_or(1);
        let sgst_id = self.ledger_id("SGST").unwrap_or(1);
        let igst_id = self.ledger_id("IGST").unwrap_or(1);

        if self.b_type == "Sales" {
            let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,?3,0)", params![v_id, party.id, grand]);
            let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,0,?3)", params![v_id, sales_id, total_taxable]);
            if total_gst > 0.0 {
                if self.b_intra_state {
                    let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,0,?3)", params![v_id, cgst_id, total_gst / 2.0]);
                    let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,0,?3)", params![v_id, sgst_id, total_gst / 2.0]);
                } else {
                    let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,0,?3)", params![v_id, igst_id, total_gst]);
                }
            }
        } else {
            let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,?3,0)", params![v_id, purch_id, total_taxable]);
            if total_gst > 0.0 {
                if self.b_intra_state {
                    let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,?3,0)", params![v_id, cgst_id, total_gst / 2.0]);
                    let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,?3,0)", params![v_id, sgst_id, total_gst / 2.0]);
                } else {
                    let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,?3,0)", params![v_id, igst_id, total_gst]);
                }
            }
            let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,0,?3)", params![v_id, party.id, grand]);
        }

        self.cart.clear();
        self.refresh();
        self.toast = format!("Saved {} (₹{:.2})", v_no, grand);
    }

    fn ui_vouchers(&mut self, ui: &mut egui::Ui) {
        card_frame().show(ui, |ui| {
            ui.columns(2, |cols| {
                if pill_toggle(&mut cols[0], "Receipt", self.v_type == "Receipt", EMERALD) {
                    self.v_type = "Receipt".into();
                }
                if pill_toggle(&mut cols[1], "Payment", self.v_type == "Payment", CRIMSON) {
                    self.v_type = "Payment".into();
                }
            });
            ui.add_space(6.0);
            ui.columns(2, |cols| {
                if pill_toggle(&mut cols[0], "Contra", self.v_type == "Contra", SKY) {
                    self.v_type = "Contra".into();
                }
                if pill_toggle(&mut cols[1], "Journal", self.v_type == "Journal", AMBER) {
                    self.v_type = "Journal".into();
                }
            });

            ui.add_space(12.0);
            if self.ledgers.len() >= 2 {
                let dr_name = self.ledgers[self.v_dr_idx.min(self.ledgers.len() - 1)].name.clone();
                ui.label(RichText::new("DEBIT (Dr) LEDGER").size(12.0).color(TXT_MUTED));
                egui::ComboBox::from_id_salt("v_dr")
                    .width(ui.available_width())
                    .selected_text(dr_name)
                    .show_ui(ui, |ui| {
                        for (i, l) in self.ledgers.iter().enumerate() {
                            ui.selectable_value(&mut self.v_dr_idx, i, &l.name);
                        }
                    });

                ui.add_space(8.0);
                let cr_name = self.ledgers[self.v_cr_idx.min(self.ledgers.len() - 1)].name.clone();
                ui.label(RichText::new("CREDIT (Cr) LEDGER").size(12.0).color(TXT_MUTED));
                egui::ComboBox::from_id_salt("v_cr")
                    .width(ui.available_width())
                    .selected_text(cr_name)
                    .show_ui(ui, |ui| {
                        for (i, l) in self.ledgers.iter().enumerate() {
                            ui.selectable_value(&mut self.v_cr_idx, i, &l.name);
                        }
                    });
            }

            ui.add_space(10.0);
            ui.label(RichText::new("AMOUNT (₹)").size(12.0).color(TXT_MUTED));
            ui.add_sized([ui.available_width(), 44.0], egui::TextEdit::singleline(&mut self.v_amt));

            ui.add_space(8.0);
            ui.label(RichText::new("NARRATION").size(12.0).color(TXT_MUTED));
            ui.add_sized([ui.available_width(), 44.0], egui::TextEdit::singleline(&mut self.v_narr));

            ui.add_space(14.0);
            if primary_btn(ui, "POST VOUCHER", EMERALD) {
                if self.v_dr_idx == self.v_cr_idx || self.ledgers.len() < 2 {
                    self.toast = "Pick two different ledgers".into();
                } else if let Ok(amt) = self.v_amt.parse::<f64>() {
                    if amt > 0.0 {
                        let dr_id = self.ledgers[self.v_dr_idx].id;
                        let cr_id = self.ledgers[self.v_cr_idx].id;
                        let v_no = self.next_v_no(&self.v_type);
                        let v_date = Local::now().format("%Y-%m-%d").to_string();
                        let _ = self.conn.execute(
                            "INSERT INTO vouchers (v_date, v_type, v_no, party_ledger_id, narration, total_amount) VALUES (?1,?2,?3,?4,?5,?6)",
                            params![v_date, self.v_type, v_no, dr_id, self.v_narr, amt],
                        );
                        let v_id = self.conn.last_insert_rowid();
                        let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,?3,0)", params![v_id, dr_id, amt]);
                        let _ = self.conn.execute("INSERT INTO voucher_entries (voucher_id, ledger_id, dr_amount, cr_amount) VALUES (?1,?2,0,?3)", params![v_id, cr_id, amt]);
                        self.v_amt.clear();
                        self.v_narr.clear();
                        self.refresh();
                        self.toast = format!("Posted {} (₹{:.2})", v_no, amt);
                    }
                }
            }
        });
    }

    fn ui_books(&mut self, ui: &mut egui::Ui) {
        ui.columns(2, |cols| {
            if pill_toggle(&mut cols[0], "Day Book", self.book_view == BookView::DayBook, EMERALD) {
                self.book_view = BookView::DayBook;
            }
            if pill_toggle(&mut cols[1], "Trial Bal", self.book_view == BookView::TrialBalance, SKY) {
                self.book_view = BookView::TrialBalance;
            }
        });
        ui.add_space(6.0);
        ui.columns(2, |cols| {
            if pill_toggle(&mut cols[0], "P & L", self.book_view == BookView::ProfitLoss, AMBER) {
                self.book_view = BookView::ProfitLoss;
            }
            if pill_toggle(&mut cols[1], "Stock", self.book_view == BookView::Stock, CRIMSON) {
                self.book_view = BookView::Stock;
            }
        });
        ui.add_space(12.0);

        match self.book_view {
            BookView::DayBook => {
                for v in &self.recent_vouchers {
                    voucher_card(ui, v);
                    ui.add_space(8.0);
                }
            }
            BookView::TrialBalance => {
                let mut tot_dr = 0.0;
                let mut tot_cr = 0.0;
                for l in &self.ledgers {
                    let net = self.ledger_net(l);
                    if net.abs() > 0.001 {
                        if net > 0.0 { tot_dr += net; } else { tot_cr += -net; }
                        let color = if net > 0.0 { CRIMSON } else { EMERALD };
                        let side = if net > 0.0 { "Dr" } else { "Cr" };
                        row_card(ui, &l.name, &l.group_name, &format!("₹{:.2} {}", net.abs(), side), color);
                        ui.add_space(6.0);
                    }
                }
                card_frame().show(ui, |ui| {
                    ui.label(RichText::new(format!("Total Dr: ₹{:.2}   |   Total Cr: ₹{:.2}", tot_dr, tot_cr)).strong().color(SKY));
                });
            }
            BookView::ProfitLoss => {
                let mut inc = 0.0;
                let mut exp = 0.0;
                for l in &self.ledgers {
                    let net = self.ledger_net(l);
                    if net.abs() < 0.001 { continue; }
                    if l.group_name == "Sales Accounts" {
                        inc += -net;
                        row_card(ui, &l.name, "Income", &format!("₹{:.2}", -net), EMERALD);
                        ui.add_space(6.0);
                    } else if l.group_name == "Purchase Accounts" || l.group_name == "Direct Expenses" || l.group_name == "Indirect Expenses" {
                        exp += net;
                        row_card(ui, &l.name, &l.group_name, &format!("₹{:.2}", net), CRIMSON);
                        ui.add_space(6.0);
                    }
                }
                let np = inc - exp;
                kpi_card(ui, if np >= 0.0 { "NET PROFIT" } else { "NET LOSS" }, &format!("₹{:.2}", np.abs()), if np >= 0.0 { EMERALD } else { CRIMSON });
            }
            BookView::Stock => {
                for it in &self.items {
                    let val = it.stock_qty * it.purchase_rate;
                    row_card(
                        ui,
                        &it.name,
                        &format!("HSN {} • Qty: {} {}", it.hsn, it.stock_qty, it.unit),
                        &format!("₹{:.2}", val),
                        AMBER,
                    );
                    ui.add_space(6.0);
                }
            }
        }
    }

    fn ui_masters(&mut self, ui: &mut egui::Ui) {
        ui.columns(2, |cols| {
            if pill_toggle(&mut cols[0], "Ledgers", self.master_view == MasterView::Ledgers, EMERALD) {
                self.master_view = MasterView::Ledgers;
            }
            if pill_toggle(&mut cols[1], "Inventory", self.master_view == MasterView::Inventory, AMBER) {
                self.master_view = MasterView::Inventory;
            }
        });
        ui.add_space(10.0);

        let toggle_txt = if self.show_master_form { "Close Form" } else { "+ Add New" };
        if primary_btn(ui, toggle_txt, SKY) {
            self.show_master_form = !self.show_master_form;
        }
        ui.add_space(10.0);

        match self.master_view {
            MasterView::Ledgers => {
                if self.show_master_form {
                    card_frame().show(ui, |ui| {
                        ui.label(RichText::new("LEDGER NAME").size(12.0).color(TXT_MUTED));
                        ui.add_sized([ui.available_width(), 42.0], egui::TextEdit::singleline(&mut self.l_name));
                        ui.add_space(6.0);
                        ui.label(RichText::new("GROUP").size(12.0).color(TXT_MUTED));
                        egui::ComboBox::from_id_salt("l_grp")
                            .width(ui.available_width())
                            .selected_text(GROUPS[self.l_group_idx])
                            .show_ui(ui, |ui| {
                                for (i, g) in GROUPS.iter().enumerate() {
                                    ui.selectable_value(&mut self.l_group_idx, i, *g);
                                }
                            });
                        ui.add_space(6.0);
                        ui.columns(2, |cols| {
                            cols[0].label(RichText::new("OPENING BAL").size(12.0).color(TXT_MUTED));
                            cols[0].add_sized([cols[0].available_width(), 40.0], egui::TextEdit::singleline(&mut self.l_bal));
                            cols[1].label(RichText::new("GSTIN").size(12.0).color(TXT_MUTED));
                            cols[1].add_sized([cols[1].available_width(), 40.0], egui::TextEdit::singleline(&mut self.l_gstin));
                        });
                        ui.add_space(8.0);
                        ui.columns(2, |cols| {
                            if pill_toggle(&mut cols[0], "Dr", self.l_btype == "Dr", CRIMSON) {
                                self.l_btype = "Dr".into();
                            }
                            if pill_toggle(&mut cols[1], "Cr", self.l_btype == "Cr", EMERALD) {
                                self.l_btype = "Cr".into();
                            }
                        });
                        ui.add_space(10.0);
                        if primary_btn(ui, "Save Ledger", EMERALD) && !self.l_name.trim().is_empty() {
                            let bal: f64 = self.l_bal.parse().unwrap_or(0.0);
                            match self.conn.execute(
                                "INSERT INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES (?1,?2,?3,?4,?5)",
                                params![self.l_name.trim(), GROUPS[self.l_group_idx], bal, self.l_btype, self.l_gstin.trim()],
                            ) {
                                Ok(_) => {
                                    self.toast = format!("Saved '{}'", self.l_name);
                                    self.l_name.clear();
                                    self.l_gstin.clear();
                                    self.show_master_form = false;
                                    self.refresh();
                                }
                                Err(e) => self.toast = format!("Error: {}", e),
                            }
                        }
                    });
                    ui.add_space(10.0);
                }

                for l in &self.ledgers {
                    let net = self.ledger_net(l);
                    let side = if net >= 0.0 { "Dr" } else { "Cr" };
                    row_card(ui, &l.name, &l.group_name, &format!("₹{:.0} {}", net.abs(), side), if net >= 0.0 { SKY } else { EMERALD });
                    ui.add_space(6.0);
                }
            }
            MasterView::Inventory => {
                if self.show_master_form {
                    card_frame().show(ui, |ui| {
                        ui.label(RichText::new("ITEM NAME").size(12.0).color(TXT_MUTED));
                        ui.add_sized([ui.available_width(), 42.0], egui::TextEdit::singleline(&mut self.i_name));
                        ui.add_space(6.0);
                        ui.columns(3, |cols| {
                            cols[0].label(RichText::new("HSN").size(11.0).color(TXT_MUTED));
                            cols[0].add_sized([cols[0].available_width(), 38.0], egui::TextEdit::singleline(&mut self.i_hsn));
                            cols[1].label(RichText::new("UNIT").size(11.0).color(TXT_MUTED));
                            cols[1].add_sized([cols[1].available_width(), 38.0], egui::TextEdit::singleline(&mut self.i_unit));
                            cols[2].label(RichText::new("GST %").size(11.0).color(TXT_MUTED));
                            cols[2].add_sized([cols[2].available_width(), 38.0], egui::TextEdit::singleline(&mut self.i_gst));
                        });
                        ui.add_space(6.0);
                        ui.columns(3, |cols| {
                            cols[0].label(RichText::new("SALE ₹").size(11.0).color(TXT_MUTED));
                            cols[0].add_sized([cols[0].available_width(), 38.0], egui::TextEdit::singleline(&mut self.i_srate));
                            cols[1].label(RichText::new("PURCH ₹").size(11.0).color(TXT_MUTED));
                            cols[1].add_sized([cols[1].available_width(), 38.0], egui::TextEdit::singleline(&mut self.i_prate));
                            cols[2].label(RichText::new("QTY").size(11.0).color(TXT_MUTED));
                            cols[2].add_sized([cols[2].available_width(), 38.0], egui::TextEdit::singleline(&mut self.i_qty));
                        });
                        ui.add_space(10.0);
                        if primary_btn(ui, "Save Item", AMBER) && !self.i_name.trim().is_empty() {
                            match self.conn.execute(
                                "INSERT INTO items (name, hsn, unit, gst_rate, sale_rate, purchase_rate, stock_qty) VALUES (?1,?2,?3,?4,?5,?6,?7)",
                                params![
                                    self.i_name.trim(),
                                    self.i_hsn.trim(),
                                    self.i_unit.trim(),
                                    self.i_gst.parse::<f64>().unwrap_or(18.0),
                                    self.i_srate.parse::<f64>().unwrap_or(0.0),
                                    self.i_prate.parse::<f64>().unwrap_or(0.0),
                                    self.i_qty.parse::<f64>().unwrap_or(0.0),
                                ],
                            ) {
                                Ok(_) => {
                                    self.toast = format!("Added '{}'", self.i_name);
                                    self.i_name.clear();
                                    self.show_master_form = false;
                                    self.refresh();
                                }
                                Err(e) => self.toast = format!("Error: {}", e),
                            }
                        }
                    });
                    ui.add_space(10.0);
                }

                for it in &self.items {
                    row_card(
                        ui,
                        &it.name,
                        &format!("Stock: {} {} • GST {}%", it.stock_qty, it.unit, it.gst_rate),
                        &format!("₹{:.0}", it.sale_rate),
                        AMBER,
                    );
                    ui.add_space(6.0);
                }
            }
        }
    }
}

impl eframe::App for LedgerProApp {
    fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
        let top_frame = Frame::none()
            .fill(BG_BAR)
            .inner_margin(Margin { left: 16.0, right: 16.0, top: 38.0, bottom: 12.0 });

        egui::TopBottomPanel::top("header").frame(top_frame).show(ctx, |ui| {
            ui.horizontal(|ui| {
                ui.label(RichText::new("LEDGERPRO").size(20.0).strong().color(EMERALD));
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    ui.label(RichText::new(&self.toast).size(12.0).color(TXT_MUTED));
                });
            });
        });

        let bot_frame = Frame::none()
            .fill(BG_BAR)
            .stroke(Stroke::new(1.0_f32, BORDER))
            .inner_margin(Margin { left: 8.0, right: 8.0, top: 8.0, bottom: 20.0 });

        egui::TopBottomPanel::bottom("bottom_nav").frame(bot_frame).show(ctx, |ui| {
            ui.columns(5, |cols| {
                if nav_item(&mut cols[0], "Home", self.tab == Tab::Home) { self.tab = Tab::Home; }
                if nav_item(&mut cols[1], "Bill", self.tab == Tab::Bill) { self.tab = Tab::Bill; }
                if nav_item(&mut cols[2], "Vouch", self.tab == Tab::Vouch) { self.tab = Tab::Vouch; }
                if nav_item(&mut cols[3], "Books", self.tab == Tab::Books) { self.tab = Tab::Books; }
                if nav_item(&mut cols[4], "Masters", self.tab == Tab::Masters) { self.tab = Tab::Masters; }
            });
        });

        let body_frame = Frame::none().fill(BG_CANVAS).inner_margin(Margin::same(14.0));
        egui::CentralPanel::default().frame(body_frame).show(ctx, |ui| {
            egui::ScrollArea::vertical().show(ui, |ui| match self.tab {
                Tab::Home => self.ui_home(ui),
                Tab::Bill => self.ui_billing(ui),
                Tab::Vouch => self.ui_vouchers(ui),
                Tab::Books => self.ui_books(ui),
                Tab::Masters => self.ui_masters(ui),
            });
        });
    }
}

fn apply_mobile_theme(ctx: &egui::Context) {
    let mut style = (*ctx.style()).clone();
    style.text_styles = [
        (TextStyle::Heading, FontId::proportional(22.0)),
        (TextStyle::Body, FontId::proportional(16.0)),
        (TextStyle::Button, FontId::proportional(16.0)),
        (TextStyle::Small, FontId::proportional(13.0)),
        (TextStyle::Monospace, FontId::monospace(15.0)),
    ]
    .into();
    style.spacing.item_spacing = Vec2::new(10.0, 10.0);
    style.spacing.button_padding = Vec2::new(12.0, 10.0);

    let mut v = egui::Visuals::dark();
    v.panel_fill = BG_CANVAS;
    v.extreme_bg_color = BG_INPUT;
    v.widgets.inactive.bg_fill = BG_INPUT;
    v.widgets.inactive.rounding = Rounding::same(10.0);
    v.widgets.hovered.bg_fill = BORDER;
    v.widgets.hovered.rounding = Rounding::same(10.0);
    v.widgets.active.bg_fill = EMERALD;
    v.widgets.active.rounding = Rounding::same(10.0);
    v.override_text_color = Some(TXT_MAIN);
    style.visuals = v;
    ctx.set_style(style);
}

fn card_frame() -> Frame {
    Frame::none()
        .fill(BG_CARD)
        .stroke(Stroke::new(1.0_f32, BORDER))
        .rounding(Rounding::same(14.0))
        .inner_margin(Margin::same(14.0))
}

fn kpi_card(ui: &mut egui::Ui, label: &str, value: &str, accent: Color32) {
    card_frame().show(ui, |ui| {
        ui.set_min_width(ui.available_width());
        ui.label(RichText::new(label).size(12.0).strong().color(accent));
        ui.add_space(4.0);
        ui.label(RichText::new(value).size(22.0).strong().color(TXT_MAIN));
    });
}

fn row_card(ui: &mut egui::Ui, title: &str, subtitle: &str, right_val: &str, accent: Color32) {
    card_frame().show(ui, |ui| {
        ui.horizontal(|ui| {
            ui.vertical(|ui| {
                ui.label(RichText::new(title).size(16.0).strong().color(TXT_MAIN));
                ui.label(RichText::new(subtitle).size(12.5).color(TXT_MUTED));
            });
            ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                ui.label(RichText::new(right_val).size(16.0).strong().color(accent));
            });
        });
    });
}

fn voucher_card(ui: &mut egui::Ui, v: &VoucherRow) {
    let color = match v.v_type.as_str() {
        "Sales" | "Receipt" => EMERALD,
        "Purchase" | "Payment" => CRIMSON,
        _ => SKY,
    };
    row_card(
        ui,
        &format!("{}  •  {}", v.v_no, v.party),
        &format!("{}  •  {}  {}", v.v_date, v.v_type, v.narration),
        &format!("₹{:.2}", v.amount),
        color,
    );
}

fn primary_btn(ui: &mut egui::Ui, label: &str, bg: Color32) -> bool {
    let btn = egui::Button::new(RichText::new(label).strong().color(Color32::from_rgb(10, 14, 20)))
        .fill(bg)
        .rounding(Rounding::same(12.0));
    ui.add_sized([ui.available_width(), 46.0], btn).clicked()
}

fn pill_toggle(ui: &mut egui::Ui, label: &str, active: bool, accent: Color32) -> bool {
    let fill = if active { accent } else { BG_INPUT };
    let txt = if active { Color32::from_rgb(10, 14, 20) } else { TXT_MUTED };
    let btn = egui::Button::new(RichText::new(label).strong().color(txt))
        .fill(fill)
        .rounding(Rounding::same(10.0));
    ui.add_sized([ui.available_width(), 42.0], btn).clicked()
}

fn nav_item(ui: &mut egui::Ui, label: &str, active: bool) -> bool {
    let fill = if active { BG_CARD } else { BG_BAR };
    let color = if active { EMERALD } else { TXT_MUTED };
    let btn = egui::Button::new(RichText::new(label).size(13.5).strong().color(color))
        .fill(fill)
        .rounding(Rounding::same(10.0));
    ui.add_sized([ui.available_width(), 44.0], btn).clicked()
}

#[cfg(target_os = "android")]
#[no_mangle]
pub fn android_main(app: winit::platform::android::activity::AndroidApp) {
    use winit::platform::android::EventLoopBuilderExtAndroid;

    let db_path = app
        .internal_data_path()
        .unwrap_or_else(|| PathBuf::from("/data/local/tmp"))
        .join("ledgerpro.db");

    let options = eframe::NativeOptions {
        event_loop_builder: Some(Box::new(move |builder| {
            builder.with_android_app(app.clone());
        })),
        ..Default::default()
    };
    let _ = eframe::run_native(
        "LedgerPro",
        options,
        Box::new(move |cc| Ok(Box::new(LedgerProApp::new(cc, db_path)))),
    );
}
