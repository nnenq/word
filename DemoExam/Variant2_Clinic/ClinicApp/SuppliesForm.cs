// Окно «Поставки лекарств от партнёров»: история поставок с фильтрами, остатки и добавление поставки.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace ClinicApp
{
    class SuppliesForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly DataGridView _stock = Ui.Grid();
        private readonly ComboBox _partner = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private readonly ComboBox _medicine = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };

        public SuppliesForm()
        {
            Text = "Поставки лекарств от партнёров";
            Ui.Style(this);
            Size = new Size(1100, 650);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить поставку", 160);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { add, back });
            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.AddRange(new Control[] {
                new Label { Text = "Партнёр:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _partner,
                new Label { Text = "Препарат:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _medicine });
            _stock.Dock = DockStyle.Bottom;
            _stock.Height = 190;
            Controls.Add(_grid);
            Controls.Add(new Label { Text = "Остатки на складе (поступило − выдано)", Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold) });
            Controls.Add(_stock);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Поставки лекарств от партнёров"));

            // первый пункт «Все» со значением DBNull — фильтр не применяется
            _partner.DisplayMember = "Name"; _partner.ValueMember = "PartnerId"; _partner.DataSource = WithAll(Repo.PartnerNames(), "PartnerId", "Name", "Все партнёры");
            _medicine.DisplayMember = "Name"; _medicine.ValueMember = "MedicineId"; _medicine.DataSource = WithAll(Repo.MedicineNames(), "MedicineId", "Name", "Все препараты");
            _partner.SelectedIndexChanged += delegate { LoadData(); };
            _medicine.SelectedIndexChanged += delegate { LoadData(); };
            add.Click += delegate { AddSupply(); };
            back.Click += delegate { Close(); };
            LoadData();
        }

        private static DataTable WithAll(DataTable t, string idColumn, string textColumn, string text)
        {
            var row = t.NewRow(); row[idColumn] = DBNull.Value; row[textColumn] = text; t.Rows.InsertAt(row, 0);
            return t;
        }

        private void LoadData()
        {
            try
            {
                Ui.Fill(_grid, Repo.Supplies(_partner.SelectedValue, _medicine.SelectedValue), "SupplyId");
                Ui.Fill(_stock, Repo.Stock());
            }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void AddSupply()
        {
            var f = new FieldForm("Добавление поставки");
            f.AddCombo("partner", "Партнёр", Repo.PartnerNames(), "PartnerId", "Name", null);
            f.AddCombo("medicine", "Препарат", Repo.MedicineNames(), "MedicineId", "Name", null);
            f.AddNumber("qty", "Количество", 10m, 1, 100000, 0);
            f.AddDate("date", "Дата поставки", DateTime.Today);
            f.ExtraCheck = form => ((DateTime)form["date"]) > DateTime.Today ? "Дата поставки не может быть в будущем." : null;
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.AddSupply((int)f["partner"], (int)f["medicine"], Convert.ToInt32(f["qty"]), (DateTime)f["date"]); LoadData(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
