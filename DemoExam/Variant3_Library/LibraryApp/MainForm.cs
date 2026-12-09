// Главное окно «Каталог книг»: поиск по названию/автору/ISBN, фильтры по жанру, автору и статусу; переходы к модулям.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace LibraryApp
{
    class MainForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly TextBox _search = new TextBox { Width = 200 };
        private readonly ComboBox _genre = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
        private readonly ComboBox _author = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        private readonly ComboBox _status = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };

        public MainForm()
        {
            Text = "Каталог книг — " + Ui.AppTitle;
            Ui.Style(this);
            Size = new Size(1250, 680);
            StartPosition = FormStartPosition.CenterScreen;

            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить книгу", 140);
            var edit = Ui.Button("Редактировать", 130, false);
            var author = Ui.Button("Новый автор", 115, false);
            var issue = Ui.Button("Выдать книгу", 125, false);
            var debts = Ui.Button("Задолженности", 135, false);
            var reserve = Ui.Button("Бронирование", 130, false);
            var readers = Ui.Button("Читатели", 95, false);
            var tests = Ui.Button("Тестирование", 120, false);
            bar.Controls.AddRange(new Control[] { add, edit, author, issue, debts, reserve, readers, tests });

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.AddRange(new Control[] {
                new Label { Text = "Поиск:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _search,
                new Label { Text = "Жанр:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _genre,
                new Label { Text = "Автор:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _author,
                new Label { Text = "Статус:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _status });

            Controls.Add(_grid);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Каталог книг"));

            _status.Items.AddRange(new object[] { "все", "доступна", "выдана" });
            _status.SelectedIndex = 0;
            LoadFilters();

            EventHandler reload = delegate { LoadBooks(); };
            _search.TextChanged += reload; _genre.SelectedIndexChanged += reload; _author.SelectedIndexChanged += reload; _status.SelectedIndexChanged += reload;
            add.Click += delegate { EditBook(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "book_id"); if (id == null) Ui.Warn("Выберите книгу в каталоге."); else EditBook((int)id); };
            _grid.CellDoubleClick += delegate { var id = Ui.Selected(_grid, "book_id"); if (id != null) EditBook((int)id); };
            author.Click += delegate { AddAuthor(); };
            issue.Click += delegate { IssueBook(); };
            debts.Click += delegate { new DebtsForm().ShowDialog(this); LoadBooks(); };
            reserve.Click += delegate { new ReservationsForm().ShowDialog(this); LoadBooks(); };
            readers.Click += delegate { new ReadersForm().ShowDialog(this); };
            tests.Click += delegate { new TestsForm().ShowDialog(this); };
            _grid.CellFormatting += (s, e) =>
            {
                if (_grid.Columns[e.ColumnIndex].Name == "Статус")
                    e.CellStyle.ForeColor = (string)e.Value == "доступна" ? Color.ForestGreen : Color.Red;
            };
            LoadBooks();
        }

        // в списки фильтров первым пунктом добавляется «Все» со значением DBNull — тогда фильтр не применяется
        private void LoadFilters()
        {
            var genres = Repo.Genres(); var g = genres.NewRow(); g["genre_id"] = DBNull.Value; g["name"] = "Все жанры"; genres.Rows.InsertAt(g, 0);
            _genre.DisplayMember = "name"; _genre.ValueMember = "genre_id"; _genre.DataSource = genres;
            var authors = Repo.Authors(); var a = authors.NewRow(); a["author_id"] = DBNull.Value; a["full_name"] = "Все авторы"; authors.Rows.InsertAt(a, 0);
            _author.DisplayMember = "full_name"; _author.ValueMember = "author_id"; _author.DataSource = authors;
        }

        private void LoadBooks()
        {
            try { Ui.Fill(_grid, Repo.Books(_search.Text, _genre.SelectedValue, _author.SelectedValue, _status.SelectedIndex <= 0 ? null : (string)_status.SelectedItem), "book_id"); }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void EditBook(int? id)
        {
            DataRow b = id == null ? null : Repo.Book(id.Value);
            var f = new FieldForm(id == null ? "Добавление книги" : "Редактирование книги");
            f.AddText("isbn", "ISBN", b == null ? null : b["isbn"], true, 20);
            f.AddText("title", "Название", b == null ? null : b["title"], true, 200);
            f.AddCombo("author", "Автор", Repo.Authors(), "author_id", "full_name", b == null ? null : b["author_id"]);
            f.AddCombo("genre", "Жанр", Repo.Genres(), "genre_id", "name", b == null ? null : b["genre_id"]);
            f.AddNumber("year", "Год издания", b == null ? (object)DateTime.Today.Year : b["publish_year"], 1400, DateTime.Today.Year, 0);
            f.AddNumber("copies", "Экземпляров", b == null ? (object)1 : b["copies_total"], 1, 1000, 0);
            f.AddText("location", "Где стоит (стеллаж)", b == null ? null : b["location"], false, 50);
            f.ExtraCheck = form =>
            {
                string isbn = (string)form["isbn"];
                if (!Calc.IsValidIsbn(isbn)) return "ISBN должен содержать 10 или 13 цифр (например, 978-5-699-12014-7).";
                if (Repo.IsbnExists(isbn, id)) return "Книга с таким ISBN уже есть в каталоге — ISBN должен быть уникальным.";
                return null;
            };
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    Repo.SaveBook(id, (string)f["isbn"], (string)f["title"], (int)f["author"], (int)f["genre"], Convert.ToInt32(f["year"]), Convert.ToInt32(f["copies"]), (string)f["location"]);
                    LoadBooks();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }

        private void AddAuthor()
        {
            var f = new FieldForm("Новый автор");
            f.AddText("name", "ФИО автора", null, true, 100);
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.AddAuthor((string)f["name"]); LoadFilters(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }

        private void IssueBook()
        {
            var f = new FieldForm("Выдача книги");
            f.AddCombo("reader", "Читатель", Repo.ReaderNames(), "reader_id", "title", null);
            f.AddCombo("book", "Книга", Repo.AvailableBooks(), "book_id", "title", Ui.Selected(_grid, "book_id"));
            f.AddNumber("days", "Срок, дней", 14m, 1, 60, 0);
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    // процедура sp_issue_book сама проверяет блокировку билета и наличие экземпляров
                    Repo.IssueBook((int)f["book"], (int)f["reader"], Convert.ToInt32(f["days"]));
                    Ui.Info("Книга выдана. Срок возврата: " + DateTime.Today.AddDays(Convert.ToInt32(f["days"])).ToString("dd.MM.yyyy") + ".");
                    LoadBooks();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
