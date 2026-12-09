// Окно «Оформление заказа»: способ доставки (радиокнопки), адрес и расстояние, расчёт стоимости, подтверждение.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace ShopApp
{
    class CheckoutForm : Form
    {
        private readonly int _customerId;
        private readonly string _promo;
        private readonly RadioButton _courier = new RadioButton { Text = "Курьер (300 руб. по городу, +50 руб./км за городом)", AutoSize = true };
        private readonly RadioButton _post = new RadioButton { Text = "Почта (200 руб. + 5 % от суммы заказа)", AutoSize = true };
        private readonly RadioButton _pickup = new RadioButton { Text = "Самовывоз (бесплатно)", AutoSize = true };
        private readonly TextBox _address = new TextBox { Width = 420 };
        private readonly NumericUpDown _distance = new NumericUpDown { Minimum = 0, Maximum = 500, Width = 90 };
        private readonly Label _result = new Label { AutoSize = true, Font = new Font("Segoe UI", 11F) };
        private readonly ErrorProvider _errors = new ErrorProvider { BlinkStyle = ErrorBlinkStyle.NeverBlink };

        public CheckoutForm(int customerId, string address, string promo, string deliveryType)
        {
            _customerId = customerId;
            _promo = promo;
            Text = "Оформление заказа";
            Ui.Style(this);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            ClientSize = new Size(560, 470);
            Controls.Add(new Label { Text = "Оформление заказа", Location = new Point(12, 12), AutoSize = true, Font = Ui.TitleFont, ForeColor = Ui.Accent });
            Controls.Add(new Label { Text = "Способ доставки:", Location = new Point(15, 60), AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold) });
            _courier.Location = new Point(25, 88); _post.Location = new Point(25, 116); _pickup.Location = new Point(25, 144);
            Controls.Add(new Label { Text = "Адрес доставки *", Location = new Point(15, 185), AutoSize = true });
            _address.Location = new Point(15, 210);
            _address.Text = address;
            Controls.Add(new Label { Text = "Расстояние за городом, км (0 — по городу):", Location = new Point(15, 250), AutoSize = true });
            _distance.Location = new Point(330, 247);
            _result.Location = new Point(15, 295);
            var confirm = Ui.Button("Подтвердить заказ", 170);
            confirm.Location = new Point(255, 415);
            var back = Ui.Button("Назад", 100, false);
            back.Location = new Point(440, 415);
            back.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { _courier, _post, _pickup, _address, _distance, _result, confirm, back });
            CancelButton = back;

            (deliveryType == "курьер" ? _courier : deliveryType == "почта" ? _post : _pickup).Checked = true;
            EventHandler recalc = delegate { Recalculate(); };
            _courier.CheckedChanged += recalc; _post.CheckedChanged += recalc; _pickup.CheckedChanged += recalc;
            _distance.ValueChanged += recalc; _address.TextChanged += recalc;
            confirm.Click += delegate { Confirm(); };
            Recalculate();
        }

        private string DeliveryType { get { return _courier.Checked ? "курьер" : _post.Checked ? "почта" : "самовывоз"; } }

        // при смене способа доставки стоимость пересчитывается сразу; адрес обязателен для курьера и почты
        private void Recalculate()
        {
            bool needAddress = DeliveryType != "самовывоз";
            _address.Enabled = needAddress;
            _distance.Enabled = DeliveryType == "курьер";
            _errors.SetError(_address, needAddress && _address.Text.Trim().Length == 0 ? "Обязательное поле для курьера и почты" : "");
            decimal goods = Repo.CartGoodsSum(_customerId);
            decimal discount = Calc.Discount(goods, Calc.PromoPercent(_promo, Repo.ActivePromoCodes()));
            decimal delivery = Calc.CalculateDelivery(goods - discount, DeliveryType, (int)_distance.Value);
            _result.Text = "Товары: " + goods.ToString("N2") + " руб.\nСкидка: −" + discount.ToString("N2") + " руб.\nДоставка: " +
                           delivery.ToString("N2") + " руб.\nИтого к оплате: " + Calc.Total(goods, discount, delivery).ToString("N2") + " руб.";
        }

        private void Confirm()
        {
            if (DeliveryType != "самовывоз" && _address.Text.Trim().Length == 0)
            {
                Ui.Warn("Для доставки курьером или почтой укажите адрес.");
                _address.Focus();
                return;
            }
            try
            {
                int order = Repo.PlaceOrder(_customerId, _promo, DeliveryType, _address.Text, (int)_distance.Value);
                Ui.Info("Заказ № " + order + " оформлен.\nНа email клиента отправлено уведомление.\nОплатить заказ можно в разделе «Мои заказы».");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}
