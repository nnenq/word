// Окно «Онлайн-бронирование»: читатель бронирует доступную книгу на 3 дня, получает email; история броней и писем.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace LibraryApp
{
    class ReservationsForm : Form
    {
        private readonly ComboBox _reader = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
        private readonly ComboBox _book = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
        private readonly DataGridView _history = Ui.Grid();
        private readonly DataGridView _mail = Ui.Grid();

        public ReservationsForm()
        {
            Text = "Онлайн-бронирование книг";
            Ui.Style(this);
            Size = new Size(1100, 640);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var reserve = Ui.Button("Забронировать на " + Calc.ReservationDays + " дня", 210);
            var cancel = Ui.Button("Отменить бронь", 150, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { reserve, cancel, back });
            var select = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            select.Controls.AddRange(new Control[] {
                new Label { Text = "Читатель:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _reader,
                new Label { Text = "Доступная книга:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _book });
            _mail.Dock = DockStyle.Bottom;
            _mail.Height = 170;
            Controls.Add(_history);
            Controls.Add(new Label { Text = "Email-уведомления читателю", Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold) });
            Controls.Add(_mail);
            Controls.Add(select);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Онлайн-бронирование книг"));

            _reader.DisplayMember = "title"; _reader.ValueMember = "reader_id"; _reader.DataSource = Repo.ReaderNames();
            LoadBooks();
            _reader.SelectedIndexChanged += delegate { LoadHistory(); };
            reserve.Click += delegate
            {
                if (_reader.SelectedValue == null || _book.SelectedValue == null) { Ui.Warn("Выберите читателя и доступную книгу."); return; }
                try
                {
                    string email = Repo.Reserve((int)_book.SelectedValue, (int)_reader.SelectedValue);
                    Ui.Info("Книга забронирована на " + Calc.ReservationDays + " дня.\nУведомление отправлено на " + email + ".");
                    LoadBooks();
                    LoadHistory();
                }
                catch (Exception ex) { Ui.Error(ex); }
            };
            cancel.Click += delegate
            {
                var id = Ui.Selected(_history, "reservation_id");
                if (id == null) { Ui.Warn("Выберите бронь в истории."); return; }
                Repo.CancelReservation((int)id);
                LoadBooks();
                LoadHistory();
            };
            back.Click += delegate { Close(); };
            LoadHistory();
        }

        private void LoadBooks() { _book.DisplayMember = "title"; _book.ValueMember = "book_id"; _book.DataSource = Repo.AvailableBooks(); }

        private void LoadHistory()
        {
            if (_reader.SelectedValue == null || !(_reader.SelectedValue is int)) return;
            Ui.Fill(_history, Repo.Reservations((int)_reader.SelectedValue), "reservation_id");
            Ui.Fill(_mail, Repo.Notifications((int)_reader.SelectedValue));
        }
    }
}
