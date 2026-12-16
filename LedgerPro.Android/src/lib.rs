use chrono::Local;
use eframe::egui;
use rusqlite::{params, Connection};
use std::path::PathBuf;

#[derive(PartialEq)]
enum Tab { Dashboard, Ledgers, Inventory, Billing, Vouchers, Reports }

#[derive(Clone)]
struct Ledger {
    id: i64, name: String, group_name: String, opening_balance: f64,
    balance_type: String, gstin: String,
}
#[derive(Clone)]
struct Item {
    id: i64, name: String, hsn: String, unit: String, gst_rate: f64,
    sale_rate: f64, purchase_rate: f64, stock_qty: f64,
}
#[derive(Clone)]
struct CartItem {
    item_id: i64, name: String, qty: f64, rate: f64, gst_rate: f64,
    taxable: f64, gst_amt: f64, total: f64,
}

struct LedgerProApp {
    conn: Connection, tab: Tab, status: String, ledgers: Vec<Ledger>, items: Vec<Item>,
    l_name: String, l_group: String, l_bal: String, l_btype: String, l_gstin: String,
    i_name: String, i_hsn: String, i_unit: String, i_gst: String,
    i_srate: String, i_prate: String, i_qty: String,
    b_type: String, b_party_idx: usize, b_tax_type: String, b_item_idx: usize,
    b_qty: String, b_rate: String, cart: Vec<CartItem>,
    v_type: String, v_dr_idx: usize, v_cr_idx: usize, v_amt: String, v_narr: String,
    report_lines: Vec<String>,
}

impl LedgerProApp {
    fn new(db_path: PathBuf) -> Self {
        let conn = Connection::open(db_path).expect("Failed to open SQLite DB");
        conn.execute_batch(
            "CREATE TABLE IF NOT EXISTS ledgers (
                id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE NOT NULL,
                group_name TEXT NOT NULL, opening_balance REAL DEFAULT 0.0,
                balance_type TEXT DEFAULT 'Dr', gstin TEXT DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS items (
                id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE NOT NULL,
                hsn TEXT DEFAULT '', unit TEXT DEFAULT 'PCS', gst_rate REAL DEFAULT 18.0,
                sale_rate REAL DEFAULT 0.0, purchase_rate REAL DEFAULT 0.0,
                stock_qty REAL DEFAULT 0.0
            );
            CREATE TABLE IF NOT EXISTS vouchers (
                id INTEGER PRIMARY KEY AUTOINCREMENT, v_date TEXT NOT NULL,
                v_type TEXT NOT NULL, v_no TEXT NOT NULL, party_ledger_id INTEGER,
                narration TEXT DEFAULT '', total_amount REAL DEFAULT 0.0
            );
            CREATE TABLE IF NOT EXISTS voucher_entries (
                id INTEGER PRIMARY KEY AUTOINCREMENT, voucher_id INTEGER NOT NULL,
                ledger_id INTEGER NOT NULL, dr_amount REAL DEFAULT 0.0,
                cr_amount REAL DEFAULT 0.0
            );"
        ).unwrap();

        let defaults = [
            ("Cash", "Cash-in-Hand", "Dr"), ("Sales Account", "Sales Accounts", "Cr"),
            ("Purchase Account", "Purchase Accounts", "Dr"), ("CGST", "Duties & Taxes", "Cr"),
            ("SGST", "Duties & Taxes", "Cr"), ("IGST", "Duties & Taxes", "Cr"),
        ];
        for (n,g,t) in defaults {
            let _ = conn.execute(
                "INSERT OR IGNORE INTO ledgers (name, group_name, opening_balance, balance_type, gstin) VALUES (?1, ?2, 0.0, ?3, '')",
                params![n,g,t],
            );
        }
        let mut app=Self {
            conn, tab:Tab::Dashboard, status:"Ready".into(), ledgers:vec![], items:vec![],
            l_name:String::new(), l_group:"Sundry Debtors".into(), l_bal:"0".into(),
            l_btype:"Dr".into(), l_gstin:String::new(), i_name:String::new(),
            i_hsn:String::new(), i_unit:"PCS".into(), i_gst:"18".into(),
            i_srate:"0".into(), i_prate:"0".into(), i_qty:"0".into(),
            b_type:"Sales".into(), b_party_idx:0,
            b_tax_type:"Intra-State (CGST+SGST)".into(), b_item_idx:0,
            b_qty:"1".into(), b_rate:"0".into(), cart:vec![],
            v_type:"Receipt".into(), v_dr_idx:0, v_cr_idx:1,
            v_amt:String::new(), v_narr:String::new(), report_lines:vec![],
        };
        app.refresh(); app
    }

    fn refresh(&mut self) {
        self.ledgers.clear();
        if let Ok(mut stmt)=self.conn.prepare("SELECT id,name,group_name,opening_balance,balance_type,gstin FROM ledgers ORDER BY name") {
            let rows=stmt.query_map([],|r| Ok(Ledger {
                id:r.get(0)?, name:r.get(1)?, group_name:r.get(2)?,
                opening_balance:r.get(3)?, balance_type:r.get(4)?, gstin:r.get(5)?,
            })).unwrap();
            for l in rows.flatten() { self.ledgers.push(l); }
        }
        self.items.clear();
        if let Ok(mut stmt)=self.conn.prepare("SELECT id,name,hsn,unit,gst_rate,sale_rate,purchase_rate,stock_qty FROM items ORDER BY name") {
            let rows=stmt.query_map([],|r| Ok(Item {
                id:r.get(0)?, name:r.get(1)?, hsn:r.get(2)?, unit:r.get(3)?,
                gst_rate:r.get(4)?, sale_rate:r.get(5)?, purchase_rate:r.get(6)?, stock_qty:r.get(7)?,
            })).unwrap();
            for it in rows.flatten() { self.items.push(it); }
        }
    }
    fn get_ledger_id(&self,name:&str)->Option<i64> {
        self.ledgers.iter().find(|l|l.name==name).map(|l|l.id)
    }
    fn next_v_no(&self,v_type:&str)->String {
        let count:i64=self.conn.query_row(
            "SELECT COUNT(*) FROM vouchers WHERE v_type=?1",params![v_type],|r|r.get(0)
        ).unwrap_or(0);
        let prefix=&v_type[..3.min(v_type.len())].to_uppercase();
        format!("{}-{:04}",prefix,count+1)
    }
    fn total_by_type(&self,v_type:&str)->f64 {
        self.conn.query_row(
            "SELECT COALESCE(SUM(total_amount),0.0) FROM vouchers WHERE v_type=?1",
            params![v_type],|r|r.get(0)
        ).unwrap_or(0.0)
    }
}

impl eframe::App for LedgerProApp {
    fn update(&mut self,ctx:&egui::Context,_frame:&mut eframe::Frame) {
        egui::TopBottomPanel::top("top_nav").show(ctx,|ui| {
            ui.heading("LedgerPro (Android Rust)");
            ui.horizontal_wrapped(|ui| {
                ui.selectable_value(&mut self.tab,Tab::Dashboard,"Dashboard");
                ui.selectable_value(&mut self.tab,Tab::Ledgers,"Ledgers");
                ui.selectable_value(&mut self.tab,Tab::Inventory,"Stock");
                ui.selectable_value(&mut self.tab,Tab::Billing,"GST Bill");
                ui.selectable_value(&mut self.tab,Tab::Vouchers,"Vouchers");
                ui.selectable_value(&mut self.tab,Tab::Reports,"Reports");
            });
            ui.label(format!("Status: {}",self.status));
        });
        egui::CentralPanel::default().show(ctx,|ui| {
            egui::ScrollArea::vertical().show(ui,|ui| match self.tab {
                Tab::Dashboard=>{
                    ui.heading("Summary");
                    ui.label(format!("Total Sales: ₹{:.2}",self.total_by_type("Sales")));
                    ui.label(format!("Total Purchases: ₹{:.2}",self.total_by_type("Purchase")));
                    ui.label(format!("Ledgers: {}",self.ledgers.len()));
                    ui.label(format!("Inventory Items: {}",self.items.len()));
                }
                Tab::Ledgers=>{
                    ui.heading("Create Ledger");
                    ui.horizontal(|ui|{ui.label("Name:");ui.text_edit_singleline(&mut self.l_name);});
                    ui.horizontal(|ui|{ui.label("Group:");ui.text_edit_singleline(&mut self.l_group);});
                    ui.horizontal(|ui|{
                        ui.label("Opening Bal:");ui.text_edit_singleline(&mut self.l_bal);
                        ui.selectable_value(&mut self.l_btype,"Dr".into(),"Dr");
                        ui.selectable_value(&mut self.l_btype,"Cr".into(),"Cr");
                    });
                    ui.horizontal(|ui|{ui.label("GSTIN:");ui.text_edit_singleline(&mut self.l_gstin);});
                    if ui.button("Save Ledger").clicked() && !self.l_name.trim().is_empty() {
                        let bal:f64=self.l_bal.parse().unwrap_or(0.0);
                        match self.conn.execute(
                            "INSERT INTO ledgers (name,group_name,opening_balance,balance_type,gstin) VALUES (?1,?2,?3,?4,?5)",
                            params![self.l_name.trim(),self.l_group.trim(),bal,self.l_btype,self.l_gstin.trim()]
                        ) {
                            Ok(_)=>{self.status=format!("Ledger '{}' saved.",self.l_name);self.l_name.clear();self.refresh();}
                            Err(e)=>self.status=format!("Error: {}",e),
                        }
                    }
                    ui.separator();
                    for l in &self.ledgers { ui.label(format!("{} [{}] — Op: ₹{:.2} {}",l.name,l.group_name,l.opening_balance,l.balance_type)); }
                }
                Tab::Inventory=>{
                    ui.heading("Add Stock Item");
                    ui.horizontal(|ui|{ui.label("Name:");ui.text_edit_singleline(&mut self.i_name);});
                    ui.horizontal(|ui|{ui.label("HSN:");ui.text_edit_singleline(&mut self.i_hsn);});
                    ui.horizontal(|ui|{ui.label("Unit:");ui.text_edit_singleline(&mut self.i_unit);});
                    ui.horizontal(|ui|{ui.label("GST %:");ui.text_edit_singleline(&mut self.i_gst);});
                    ui.horizontal(|ui|{ui.label("Sale Rate:");ui.text_edit_singleline(&mut self.i_srate);});
                    ui.horizontal(|ui|{ui.label("Purchase Rate:");ui.text_edit_singleline(&mut self.i_prate);});
                    ui.horizontal(|ui|{ui.label("Opening Qty:");ui.text_edit_singleline(&mut self.i_qty);});
                    if ui.button("Save Item").clicked() && !self.i_name.trim().is_empty() {
                        let res=self.conn.execute(
                            "INSERT INTO items (name,hsn,unit,gst_rate,sale_rate,purchase_rate,stock_qty) VALUES (?1,?2,?3,?4,?5,?6,?7)",
                            params![self.i_name.trim(),self.i_hsn.trim(),self.i_unit.trim(),
                                self.i_gst.parse::<f64>().unwrap_or(18.0),
                                self.i_srate.parse::<f64>().unwrap_or(0.0),
                                self.i_prate.parse::<f64>().unwrap_or(0.0),
                                self.i_qty.parse::<f64>().unwrap_or(0.0)]
                        );
                        match res {
                            Ok(_)=>{self.status=format!("Item '{}' saved.",self.i_name);self.i_name.clear();self.refresh();}
                            Err(e)=>self.status=format!("Error: {}",e),
                        }
                    }
                    ui.separator();
                    for it in &self.items {ui.label(format!("{} (HSN {}) | Stock: {} {} | Sale: ₹{:.2}",it.name,it.hsn,it.stock_qty,it.unit,it.sale_rate));}
                }
                Tab::Billing=>{
                    ui.heading("GST Invoice");
                    ui.horizontal(|ui|{
                        ui.selectable_value(&mut self.b_type,"Sales".into(),"Sales");
                        ui.selectable_value(&mut self.b_type,"Purchase".into(),"Purchase");
                    });
                    ui.horizontal(|ui|{
                        ui.selectable_value(&mut self.b_tax_type,"Intra-State (CGST+SGST)".into(),"CGST+SGST");
                        ui.selectable_value(&mut self.b_tax_type,"Inter-State (IGST)".into(),"IGST");
                    });
                    if !self.ledgers.is_empty() {
                        egui::ComboBox::from_label("Party")
                            .selected_text(&self.ledgers[self.b_party_idx.min(self.ledgers.len()-1)].name)
                            .show_ui(ui,|ui|{for (i,l) in self.ledgers.iter().enumerate(){ui.selectable_value(&mut self.b_party_idx,i,&l.name);}});
                    }
                    if !self.items.is_empty() {
                        egui::ComboBox::from_label("Item")
                            .selected_text(&self.items[self.b_item_idx.min(self.items.len()-1)].name)
                            .show_ui(ui,|ui|{for (i,it) in self.items.iter().enumerate(){ui.selectable_value(&mut self.b_item_idx,i,&it.name);}});
                    }
                    ui.horizontal(|ui|{ui.label("Qty:");ui.text_edit_singleline(&mut self.b_qty);ui.label("Rate:");ui.text_edit_singleline(&mut self.b_rate);});
                    if ui.button("Add to Bill").clicked() && !self.items.is_empty() {
                        let it=&self.items[self.b_item_idx.min(self.items.len()-1)];
                        let qty:f64=self.b_qty.parse().unwrap_or(1.0);
                        let rate:f64=self.b_rate.parse().unwrap_or(it.sale_rate);
                        let taxable=qty*rate;let gst_amt=taxable*it.gst_rate/100.0;
                        self.cart.push(CartItem{item_id:it.id,name:it.name.clone(),qty,rate,gst_rate:it.gst_rate,taxable,gst_amt,total:taxable+gst_amt});
                    }
                    ui.separator();
                    let grand:f64=self.cart.iter().map(|c|c.total).sum();
                    for c in &self.cart {ui.label(format!("{} x {} @ ₹{:.2} (+{}% GST) = ₹{:.2}",c.name,c.qty,c.rate,c.gst_rate,c.total));}
                    ui.heading(format!("Grand Total: ₹{:.2}",grand));
                    if ui.button("Save GST Invoice").clicked() && !self.cart.is_empty() && !self.ledgers.is_empty() {
                        let party=self.ledgers[self.b_party_idx.min(self.ledgers.len()-1)].clone();
                        let v_no=self.next_v_no(&self.b_type);
                        let v_date=Local::now().format("%Y-%m-%d").to_string();
                        let total_taxable:f64=self.cart.iter().map(|c|c.taxable).sum();
                        let total_gst:f64=self.cart.iter().map(|c|c.gst_amt).sum();
                        let _=self.conn.execute(
                            "INSERT INTO vouchers (v_date,v_type,v_no,party_ledger_id,narration,total_amount) VALUES (?1,?2,?3,?4,?5,?6)",
                            params![v_date,self.b_type,v_no,party.id,format!("{} Invoice",self.b_type),grand]
                        );
                        let v_id=self.conn.last_insert_rowid();
                        for c in &self.cart {
                            let sql=if self.b_type=="Sales" {"UPDATE items SET stock_qty=stock_qty-?1 WHERE id=?2"} else {"UPDATE items SET stock_qty=stock_qty+?1 WHERE id=?2"};
                            let _=self.conn.execute(sql,params![c.qty,c.item_id]);
                        }
                        let sales_id=self.get_ledger_id("Sales Account").unwrap_or(1);
                        let purch_id=self.get_ledger_id("Purchase Account").unwrap_or(1);
                        let cgst_id=self.get_ledger_id("CGST").unwrap_or(1);
                        let sgst_id=self.get_ledger_id("SGST").unwrap_or(1);
                        let igst_id=self.get_ledger_id("IGST").unwrap_or(1);
                        if self.b_type=="Sales" {
                            let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,?3,0)",params![v_id,party.id,grand]);
                            let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,0,?3)",params![v_id,sales_id,total_taxable]);
                            if self.b_tax_type.contains("Intra") {
                                let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,0,?3)",params![v_id,cgst_id,total_gst/2.0]);
                                let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,0,?3)",params![v_id,sgst_id,total_gst/2.0]);
                            } else {
                                let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,0,?3)",params![v_id,igst_id,total_gst]);
                            }
                        } else {
                            let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,?3,0)",params![v_id,purch_id,total_taxable]);
                            if self.b_tax_type.contains("Intra") {
                                let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,?3,0)",params![v_id,cgst_id,total_gst/2.0]);
                                let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,?3,0)",params![v_id,sgst_id,total_gst/2.0]);
                            } else {
                                let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,?3,0)",params![v_id,igst_id,total_gst]);
                            }
                            let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,0,?3)",params![v_id,party.id,grand]);
                        }
                        self.cart.clear();self.refresh();self.status=format!("Saved Invoice {} (₹{:.2})",v_no,grand);
                    }
                }
                Tab::Vouchers=>{
                    ui.heading("Post Voucher (Dr/Cr)");
                    ui.horizontal(|ui|{for vt in ["Receipt","Payment","Contra","Journal"]{ui.selectable_value(&mut self.v_type,vt.into(),vt);}});
                    if self.ledgers.len()>=2 {
                        egui::ComboBox::from_label("Debit (Dr)")
                            .selected_text(&self.ledgers[self.v_dr_idx.min(self.ledgers.len()-1)].name)
                            .show_ui(ui,|ui|{for (i,l) in self.ledgers.iter().enumerate(){ui.selectable_value(&mut self.v_dr_idx,i,&l.name);}});
                        egui::ComboBox::from_label("Credit (Cr)")
                            .selected_text(&self.ledgers[self.v_cr_idx.min(self.ledgers.len()-1)].name)
                            .show_ui(ui,|ui|{for (i,l) in self.ledgers.iter().enumerate(){ui.selectable_value(&mut self.v_cr_idx,i,&l.name);}});
                    }
                    ui.horizontal(|ui|{ui.label("Amount:");ui.text_edit_singleline(&mut self.v_amt);});
                    ui.horizontal(|ui|{ui.label("Narration:");ui.text_edit_singleline(&mut self.v_narr);});
                    if ui.button("Post Voucher").clicked() && self.v_dr_idx!=self.v_cr_idx {
                        if let Ok(amt)=self.v_amt.parse::<f64>() {if amt>0.0 {
                            let dr_id=self.ledgers[self.v_dr_idx].id;let cr_id=self.ledgers[self.v_cr_idx].id;
                            let v_no=self.next_v_no(&self.v_type);let v_date=Local::now().format("%Y-%m-%d").to_string();
                            let _=self.conn.execute(
                                "INSERT INTO vouchers (v_date,v_type,v_no,party_ledger_id,narration,total_amount) VALUES (?1,?2,?3,?4,?5,?6)",
                                params![v_date,self.v_type,v_no,dr_id,self.v_narr,amt]
                            );
                            let v_id=self.conn.last_insert_rowid();
                            let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,?3,0)",params![v_id,dr_id,amt]);
                            let _=self.conn.execute("INSERT INTO voucher_entries (voucher_id,ledger_id,dr_amount,cr_amount) VALUES (?1,?2,0,?3)",params![v_id,cr_id,amt]);
                            self.v_amt.clear();self.v_narr.clear();self.status=format!("Posted {} (₹{:.2})",v_no,amt);
                        }}
                    }
                }
                Tab::Reports=>{
                    ui.horizontal(|ui|{
                        if ui.button("Day Book").clicked() {
                            self.report_lines.clear();
                            if let Ok(mut stmt)=self.conn.prepare("SELECT v_date,v_no,v_type,total_amount,narration FROM vouchers ORDER BY id DESC") {
                                let rows=stmt.query_map([],|r|Ok(format!("{} | {} ({}) | ₹{:.2} | {}",r.get::<_,String>(0)?,r.get::<_,String>(1)?,r.get::<_,String>(2)?,r.get::<_,f64>(3)?,r.get::<_,String>(4)?))).unwrap();
                                for line in rows.flatten(){self.report_lines.push(line);}
                            }
                        }
                        if ui.button("Trial Balance").clicked() {
                            self.report_lines.clear();
                            for l in &self.ledgers {
                                let (dr,cr):(f64,f64)=self.conn.query_row(
                                    "SELECT COALESCE(SUM(dr_amount),0),COALESCE(SUM(cr_amount),0) FROM voucher_entries WHERE ledger_id=?1",
                                    params![l.id],|r|Ok((r.get(0)?,r.get(1)?))
                                ).unwrap_or((0.0,0.0));
                                let op_dr=if l.balance_type=="Dr"{l.opening_balance}else{0.0};
                                let op_cr=if l.balance_type=="Cr"{l.opening_balance}else{0.0};
                                let net=(op_dr+dr)-(op_cr+cr);
                                if net.abs()>0.001 {
                                    let side=if net>0.0{"Dr"}else{"Cr"};
                                    self.report_lines.push(format!("{} [{}] : ₹{:.2} {}",l.name,l.group_name,net.abs(),side));
                                }
                            }
                        }
                    });
                    ui.separator();for line in &self.report_lines{ui.label(line);}
                }
            });
        });
    }
}

#[cfg(target_os="android")]
#[no_mangle]
fn android_main(app:eframe::egui_winit::winit::platform::android::activity::AndroidApp) {
    let db_path=app.internal_data_path().unwrap_or_else(||PathBuf::from("/data/local/tmp")).join("ledgerpro.db");
    let options=eframe::NativeOptions{android_app:Some(app),..Default::default()};
    let _=eframe::run_native("LedgerPro",options,Box::new(move |_cc|Ok(Box::new(LedgerProApp::new(db_path)))));
}
