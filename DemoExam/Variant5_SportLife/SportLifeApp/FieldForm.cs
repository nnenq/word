// Универсальное окно ввода данных: поля добавляются кодом (текст, маска, число, дата, выпадающий список).
// Обязательные поля и форматы (email, телефон) проверяются при вводе — неверное поле подсвечивается.
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace SportLifeApp
{
    class FieldForm : Form
    {
        private class Field
        {
            public string Label;
            public Control Input;
            public bool Required;
            public Func<string, bool> Check;   // проверка формата (null — без проверки)
            public string CheckMessage;
        }

        private readonly Dictionary<string, Field> _fields = new Dictionary<string, Field>();
        private readonly List<string> _order = new List<string>();
        private readonly ErrorProvider _errors = new ErrorProvider { BlinkStyle = ErrorBlinkStyle.NeverBlink };
        private int _y = 60;

        /// <summary>Дополнительная проверка всей формы перед сохранением: вернуть текст ошибки или null.</summary>
        public Func<FieldForm, string> ExtraCheck = null;

        public FieldForm(string title)
        {
            Text = title;
            Ui.Style(this);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            Controls.Add(new Label { Text = title, Location = new Point(12, 12), AutoSize = true, Font = Ui.TitleFont, ForeColor = Ui.Accent });
        }

        private void Add(string key, string label, Control input, bool required, Func<string, bool> check = null, string checkMessage = null)
        {
            var lbl = new Label { Text = label + (required ? " *" : ""), Location = new Point(15, _y + 4), AutoSize = true };
            input.Location = new Point(190, _y);
            input.Width = 290;
            Controls.Add(lbl);
            Controls.Add(input);
            var f = new Field { Label = label, Input = input, Required = required, Check = check, CheckMessage = checkMessage };
            _fields[key] = f;
            _order.Add(key);
            _y += 38;
            // проверка «в реальном времени»: подсветка поля сразу при вводе
            input.TextChanged += delegate { Validate(f); };
        }

        private string Problem(Field f)
        {
            string text = TextOf(f.Input);
            if (f.Required && text.Length == 0) return "Обязательное поле";
            if (text.Length > 0 && f.Check != null && !f.Check(text)) return f.CheckMessage;
            return null;
        }

        private void Validate(Field f)
        {
            string p = Problem(f);
            _errors.SetError(f.Input, p ?? "");
            if (f.Input is TextBoxBase) f.Input.BackColor = p == null ? Color.White : Color.FromArgb(255, 235, 235);
        }

        private static string TextOf(Control c)
        {
            var m = c as MaskedTextBox;
            if (m != null) return m.MaskCompleted ? m.Text.Trim() : (m.Text.Replace("_", "").Trim().Length == 0 ? "" : "?");
            var combo = c as ComboBox;
            if (combo != null) return combo.SelectedIndex < 0 ? "" : "x";
            return c.Text.Trim();
        }

        public void AddText(string key, string label, object value, bool required, int maxLength = 100)
        {
            Add(key, label, new TextBox { Text = Str(value), MaxLength = maxLength }, required);
        }

        public void AddEmail(string key, string label, object value, bool required)
        {
            Add(key, label, new TextBox { Text = Str(value), MaxLength = 100 }, required, Ui.IsEmail, "Email в формате name@mail.ru");
        }

        /// <summary>Телефон с маской +7 (999) 999-99-99.</summary>
        public void AddPhone(string key, string label, object value, bool required)
        {
            var m = new MaskedTextBox("+7 (000) 000-00-00") { Text = Str(value) };
            Add(key, label, m, required, s => s != "?", "Телефон введён не полностью");
        }

        /// <summary>Поле с маской (например, полис 0000 0000 0000 0000).</summary>
        public void AddMasked(string key, string label, object value, string mask, bool required)
        {
            var m = new MaskedTextBox(mask) { Text = Str(value) };
            Add(key, label, m, required, s => s != "?", "Поле заполнено не полностью");
        }

        /// <summary>Дата с маской ДД.ММ.ГГГГ и проверкой (дата существует, не в будущем, не раньше 1900 года).</summary>
        public void AddMaskedDate(string key, string label, object value, bool required)
        {
            var m = new MaskedTextBox("00/00/0000") { ValidatingType = typeof(DateTime) };
            if (value != null && value != DBNull.Value) m.Text = Convert.ToDateTime(value).ToString("dd.MM.yyyy");
            Add(key, label, m, required, s => ParseDate(s) != null, "Неверная дата (формат ДД.ММ.ГГГГ, не в будущем)");
        }

        private static DateTime? ParseDate(string s)
        {
            DateTime d;
            if (!DateTime.TryParseExact(s.Replace('/', '.').Replace(',', '.'), "dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture,
                                        System.Globalization.DateTimeStyles.None, out d)) return null;
            if (d.Year < 1900 || d > DateTime.Today) return null;
            return d;
        }

        /// <summary>Значение поля даты с маской (null — не заполнено).</summary>
        public DateTime? DateOf(string key) { return ParseDate(TextOf(_fields[key].Input)); }

        public void AddNumber(string key, string label, object value, decimal min, decimal max, int decimals)
        {
            var num = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = decimals, ThousandsSeparator = true };
            if (decimals > 0) num.Increment = decimals == 1 ? 0.1m : 0.01m;
            decimal v = value == null || value == DBNull.Value ? min : Convert.ToDecimal(value);
            num.Value = Math.Max(min, Math.Min(max, v));
            Add(key, label, num, true);
        }

        public void AddDate(string key, string label, object value)
        {
            var date = new DateTimePicker { Format = DateTimePickerFormat.Short };
            date.Value = value == null || value == DBNull.Value ? DateTime.Today : Convert.ToDateTime(value);
            Add(key, label, date, true);
        }

        public void AddDateTime(string key, string label, object value)
        {
            var date = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm" };
            date.Value = value == null || value == DBNull.Value ? DateTime.Now : Convert.ToDateTime(value);
            Add(key, label, date, true);
        }

        public void AddCheck(string key, string label, bool value)
        {
            Add(key, label, new CheckBox { Checked = value, Text = "" }, false);
        }

        /// <summary>Выпадающий список из таблицы: показывается textColumn, значение — valueColumn.</summary>
        public void AddCombo(string key, string label, DataTable table, string valueColumn, string textColumn, object selected)
        {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            combo.DisplayMember = textColumn;
            combo.ValueMember = valueColumn;
            combo.DataSource = table;
            Add(key, label, combo, true);
            // значение выбираем после показа окна: до этого список ещё не заполнен
            if (selected != null && selected != DBNull.Value)
                Shown += delegate { combo.SelectedValue = selected; };
        }

        public void AddList(string key, string label, string[] items, string selected)
        {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            combo.Items.AddRange(items);
            combo.SelectedItem = string.IsNullOrEmpty(selected) ? items[0] : selected;
            Add(key, label, combo, true);
        }

        /// <summary>Значение поля после нажатия «Сохранить».</summary>
        public object this[string key]
        {
            get
            {
                Control c = _fields[key].Input;
                if (c is NumericUpDown) return ((NumericUpDown)c).Value;
                if (c is CheckBox) return ((CheckBox)c).Checked;
                var picker = c as DateTimePicker;
                if (picker != null)
                {
                    DateTime v = picker.Value;
                    return picker.Format == DateTimePickerFormat.Custom ? new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0) : v.Date;
                }
                var combo = c as ComboBox;
                if (combo != null) return combo.DataSource != null ? combo.SelectedValue : combo.SelectedItem;
                var m = c as MaskedTextBox;
                if (m != null) return m.MaskCompleted ? m.Text.Trim() : "";
                return c.Text.Trim();
            }
        }

        public Control InputOf(string key) { return _fields[key].Input; }

        private static string Str(object v) { return v == null || v == DBNull.Value ? "" : v.ToString(); }

        private bool _built;

        protected override void OnLoad(EventArgs e)
        {
            if (_built) { base.OnLoad(e); return; }   // окно открыто повторно (после ошибки) — кнопки уже есть
            _built = true;
            var ok = Ui.Button("Сохранить", 115);
            ok.Location = new Point(250, _y + 12);
            var cancel = Ui.Button("Назад", 105, false);
            cancel.Location = new Point(375, _y + 12);
            cancel.DialogResult = DialogResult.Cancel;
            ok.Click += OkClick;
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            ClientSize = new Size(500, _y + 62);
            base.OnLoad(e);
        }

        private void OkClick(object sender, EventArgs e)
        {
            foreach (string key in _order)
            {
                Field f = _fields[key];
                string p = Problem(f);
                Validate(f);
                if (p != null)
                {
                    Ui.Warn("Поле «" + f.Label + "»: " + p.ToLower() + ".");
                    f.Input.Focus();
                    return;
                }
            }
            if (ExtraCheck != null)
            {
                string err = ExtraCheck(this);
                if (err != null) { Ui.Warn(err); return; }
            }
            DialogResult = DialogResult.OK;
        }
    }
}
