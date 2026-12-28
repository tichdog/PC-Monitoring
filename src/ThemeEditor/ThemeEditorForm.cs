using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Drawing.Text;
using LiteMonitor.src.Core;

namespace LiteMonitor.ThemeEditor
{
    /// <summary>




    /// </summary>
    public class ThemeEditorForm : Form
    {

        private ListBox? lstThemes;
        private Button? btnNew;
        private Button? btnRename;
        private Button? btnCopy;
        private Button? btnDelete;


        private TabControl? tab;
        private Panel? pageLayout;
        private Panel? pageFont;
        private Panel? pageColors;


        private ThemePreviewControl? preview;

        private Theme? _theme;
        private string _currentThemeName = "";


        private InstalledFontCollection _fontCollection;

        public ThemeEditorForm()
        {
            Text = "Редактор тем LiteMonitor";
            StartPosition = FormStartPosition.CenterScreen;


            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);


            int baseWidth = 1050;
            int baseHeight = 720;


            using (Graphics g = CreateGraphics())
            {
                float dpiScaleX = g.DpiX / 96f;
                float dpiScaleY = g.DpiY / 96f;

                Width = (int)(baseWidth * dpiScaleX);
                Height = (int)(baseHeight * dpiScaleY);
                MinimumSize = new Size((int)(baseWidth * dpiScaleX), (int)(baseHeight * dpiScaleY));
            }

            DoubleBuffered = true;

            _fontCollection = new InstalledFontCollection();

            BuildUI();
            LoadThemeList();
        }

        // ============================================================

        // ============================================================
        private void BuildUI()
        {

            float dpiScale = GetDpiScale();


            tab = new TabControl
            {
                Dock = DockStyle.Fill,
                Alignment = TabAlignment.Top,
                Font = new Font("Microsoft YaHei UI", 10)
            };

            pageLayout = new Panel { AutoScroll = true, Dock = DockStyle.Fill };
            pageFont = new Panel { AutoScroll = true, Dock = DockStyle.Fill };
            pageColors = new Panel { AutoScroll = true, Dock = DockStyle.Fill };


            var tpColors = new TabPage(" Цвета ");
            tpColors.Controls.Add(pageColors);
            tab.TabPages.Add(tpColors);

            var tpFont = new TabPage(" Шрифт ");
            tpFont.Controls.Add(pageFont);
            tab.TabPages.Add(tpFont);

            var tpLayout = new TabPage(" Макет ");
            tpLayout.Controls.Add(pageLayout);
            tab.TabPages.Add(tpLayout);






            preview = new ThemePreviewControl
            {
                Dock = DockStyle.Right,
                Width = (int)((this.Width / 3.0) * dpiScale),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };


            var leftPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = (int)(220 * dpiScale),
                Padding = new Padding((int)(10 * dpiScale)),
                BackColor = Color.WhiteSmoke
            };

            lstThemes = new ListBox
            {
                Dock = DockStyle.Top,
                Height = (int)(500 * dpiScale),
                Font = new Font("Microsoft YaHei UI", 10),
            };
            lstThemes.SelectedIndexChanged += (_, __) => LoadSelectedTheme();
            leftPanel.Controls.Add(lstThemes);


            btnDelete = new Button { Text = "Удалить тему", Dock = DockStyle.Top, Height = (int)(40 * dpiScale) };
            btnDelete.Click += (_, __) => CmdDeleteTheme();
            leftPanel.Controls.Add(btnDelete);

            btnCopy = new Button { Text = "Копировать тему", Dock = DockStyle.Top, Height = (int)(40 * dpiScale) };
            btnCopy.Click += (_, __) => CmdCopyTheme();
            leftPanel.Controls.Add(btnCopy);

            btnRename = new Button { Text = "Переименовать тему", Dock = DockStyle.Top, Height = (int)(40 * dpiScale) };
            btnRename.Click += (_, __) => CmdRenameTheme();
            leftPanel.Controls.Add(btnRename);


            btnNew = new Button { Text = "Новая тема", Dock = DockStyle.Top, Height = (int)(40 * dpiScale) };
            btnNew.Click += (_, __) => CmdNewTheme();
            leftPanel.Controls.Add(btnNew);


            Controls.Add(tab);
            Controls.Add(preview);
            Controls.Add(leftPanel);


            void UpdatePreviewWidth()
            {

                int remainingWidth = this.Width - leftPanel.Width - (int)(20 * dpiScale);
                preview.Width = Math.Max((int)(240 * dpiScale), remainingWidth / 3);
            }


            UpdatePreviewWidth();


            this.Resize += (_, __) =>
            {
                UpdatePreviewWidth();
            };
        }

        // ============================================================

        // ============================================================
        private void LoadThemeList()
        {
            lstThemes.Items.Clear();
            foreach (var t in ThemeFileService.ListThemes())
                lstThemes.Items.Add(t);

            if (lstThemes.Items.Count > 0)
                lstThemes.SelectedIndex = 0;
        }

        // ============================================================

        // ============================================================
        private float GetDpiScale()
        {
            using (Graphics g = CreateGraphics())
            {
                return g.DpiX / 96f;
            }
        }

        // ============================================================

        // ============================================================
        private void LoadSelectedTheme()
        {
            if (lstThemes.SelectedItem == null) return;

            _currentThemeName = lstThemes.SelectedItem.ToString()!;
            try
            {
                _theme = ThemeFileService.LoadTheme(_currentThemeName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить тему:\n" + ex.Message);
                return;
            }

            BuildLayoutPage();
            BuildFontPage();
            BuildColorsPage();

            preview.SetTheme(_theme);
        }


        // ============================================================

        // ============================================================
        private void BuildLayoutPage()
        {
            pageLayout.Controls.Clear();
            if (_theme == null) return;

            float dpiScale = GetDpiScale();
            int y = (int)(10 * dpiScale);

            NumericUpDown AddNum(string label, Func<int> get, Action<int> set)
            {
                pageLayout.Controls.Add(new Label
                {
                    Text = label,
                    Location = new Point((int)(10 * dpiScale), y + (int)(4 * dpiScale)),
                    Width = (int)(240 * dpiScale),
                    Height = (int)(25 * dpiScale) // Fix DPI clipping
                });

                var n = new NumericUpDown
                {
                    Location = new Point((int)(260 * dpiScale), y),
                    Width = (int)(100 * dpiScale),
                    Minimum = 0,
                    Maximum = 2000,
                    Value = get()
                };
                n.ValueChanged += (_, __) => { set((int)n.Value); preview.SetTheme(_theme!); };
                pageLayout.Controls.Add(n);

                y += (int)(36 * dpiScale);
                return n;
            }

            var L = _theme.Layout;


            pageLayout.Controls.Add(new Label
            {
                Text = "Примечание: скругление окна не отображается в предпросмотре и изменяется только в Windows 10",
                Location = new Point((int)(10 * dpiScale), y),
                Width = (int)(350 * dpiScale),
                Height = (int)(20 * dpiScale), // Fix DPI clipping
                ForeColor = Color.Gray,
                Font = new Font("Microsoft YaHei UI", 8f)
            });
            y += (int)(25 * dpiScale);
            AddNum("Скругление окна / CornerRadius (px)", () => L.CornerRadius, v => L.CornerRadius = v);
            AddNum("Высота строки / RowHeight (px)", () => L.RowHeight, v => L.RowHeight = v);
            AddNum("Отступы / Padding (px)", () => L.Padding, v => L.Padding = v);
            AddNum("Скругление групп / GroupRadius (px)", () => L.GroupRadius, v => L.GroupRadius = v);
            AddNum("Отступы групп / GroupPadding (px)", () => L.GroupPadding, v => L.GroupPadding = v);
            AddNum("Интервал групп / GroupSpacing (px)", () => L.GroupSpacing, v => L.GroupSpacing = v);
            AddNum("Нижний отступ групп / GroupBottom (px)", () => L.GroupBottom, v => L.GroupBottom = v);
            AddNum("Интервал элементов / ItemGap (px)", () => L.ItemGap, v => L.ItemGap = v);
            AddNum("Смещение заголовка группы / GroupTitleOffset (px)", () => L.GroupTitleOffset, v => L.GroupTitleOffset = v);

            AddSaveButton(pageLayout);
        }


        // ============================================================

        // ============================================================
        private void BuildFontPage()
        {
            pageFont.Controls.Clear();
            if (_theme == null) return;

            float dpiScale = GetDpiScale();
            int y = (int)(10 * dpiScale);


            var fonts = _fontCollection.Families.Select(f => f.Name).OrderBy(n => n).ToList();

            ComboBox AddFontCombo(string label, Func<string> get, Action<string> set)
            {
                pageFont.Controls.Add(new Label
                {
                    Text = label,
                    Location = new Point((int)(10 * dpiScale), y + (int)(4 * dpiScale)),
                    Width = (int)(180 * dpiScale),
                    Height = (int)(25 * dpiScale) // Fix DPI clipping
                });

                var combo = new ComboBox
                {
                    Location = new Point((int)(200 * dpiScale), y),
                    Width = (int)(180 * dpiScale),
                    DropDownStyle = ComboBoxStyle.DropDownList
                };

                combo.Items.AddRange(fonts.ToArray());
                combo.SelectedItem = get();
                combo.SelectedIndexChanged += (_, __) =>
                {
                    set(combo.SelectedItem.ToString()!);
                    _theme!.BuildFonts();
                    preview.SetTheme(_theme!);
                };

                pageFont.Controls.Add(combo);
                y += (int)(36 * dpiScale);

                return combo;
            }

            NumericUpDown AddNum(string label, Func<double> get, Action<int> set)
            {
                pageFont.Controls.Add(new Label
                {
                    Text = label,
                    Location = new Point((int)(10 * dpiScale), y + (int)(4 * dpiScale)),
                    Width = (int)(180 * dpiScale),
                    Height = (int)(25 * dpiScale) // Fix DPI clipping
                });

                var n = new NumericUpDown
                {
                    Location = new Point((int)(200 * dpiScale), y),
                    Width = (int)(150 * dpiScale),
                    Minimum = 8,
                    Maximum = 72,
                    Value = (decimal)get()
                };
                n.ValueChanged += (_, __) =>
                {
                    set((int)n.Value);
                    _theme!.BuildFonts();
                    preview.SetTheme(_theme!);
                };
                pageFont.Controls.Add(n);

                y += (int)(36 * dpiScale);
                return n;
            }

            var F = _theme.Font;

            AddFontCombo("Основной шрифт / Font Family", () => F.Family, v => F.Family = v);
            AddFontCombo("Шрифт значений / Value Font", () => F.ValueFamily, v => F.ValueFamily = v);

            AddNum("Размер заголовка / Title Size (pt)", () => F.Title, v => F.Title = v);
            AddNum("Размер заголовка группы / GroupTitle Size (pt)", () => F.Group, v => F.Group = v);
            AddNum("Размер элементов / Item Size (pt)", () => F.Item, v => F.Item = v);
            AddNum("Размер значений / Value Size (pt)", () => F.Value, v => F.Value = v);

            var chkBold = new CheckBox
            {
                Text = "Жирный / Bold",
                Location = new Point((int)(10 * dpiScale), y),
                Checked = F.Bold
            };
            chkBold.CheckedChanged += (_, __) =>
            {
                F.Bold = chkBold.Checked;
                _theme.BuildFonts();
                preview.SetTheme(_theme!);
            };
            pageFont.Controls.Add(chkBold);

            y += (int)(40 * dpiScale);

            AddSaveButton(pageFont);
        }


        // ============================================================

        // ============================================================
        private void BuildColorsPage()
        {
            pageColors.Controls.Clear();
            if (_theme == null) return;

            float dpiScale = GetDpiScale();
            int y = (int)(10 * dpiScale);

            Button AddColor(string label, Func<string> get, Action<string> set)
            {
                pageColors.Controls.Add(new Label
                {
                    Text = label,
                    Location = new Point((int)(10 * dpiScale), y + (int)(6 * dpiScale)),
                    Width = (int)(210 * dpiScale),
                    Height = (int)(25 * dpiScale) // Fix DPI clipping
                });


                Color currentColor = ThemeManager.ParseColor(get());


                var brightness = (currentColor.R * 0.299 + currentColor.G * 0.587 + currentColor.B * 0.114);
                var textColor = brightness > 127 ? Color.Black : Color.White;

                var btn = new Button
                {
                    Location = new Point((int)(220 * dpiScale), y),
                    Width = (int)(120 * dpiScale),
                    Height = (int)(30 * dpiScale),
                    Text = get(),
                    BackColor = currentColor,
                    ForeColor = textColor
                };

                btn.Click += (_, __) =>
                {
                    using var cd = new ColorDialog();
                    cd.Color = ThemeManager.ParseColor(get());

                    cd.AllowFullOpen = true;
                    cd.FullOpen = true;
                    cd.AnyColor = true;
                    cd.SolidColorOnly = false;
                    cd.ShowHelp = false;

                    if (cd.ShowDialog() == DialogResult.OK)
                    {
                        string hex = $"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}";
                        set(hex);
                        btn.Text = hex;
                        btn.BackColor = cd.Color;

                        var newBrightness = (cd.Color.R * 0.299 + cd.Color.G * 0.587 + cd.Color.B * 0.114);
                        btn.ForeColor = newBrightness > 127 ? Color.Black : Color.White;
                        preview.SetTheme(_theme!);
                    }
                };

                pageColors.Controls.Add(btn);

                y += (int)(45 * dpiScale);
                return btn;
            }

            var C = _theme.Color;

            AddColor("Фон / Background", () => C.Background, v => C.Background = v);
            AddColor("Фон групп / GroupBackground", () => C.GroupBackground, v => C.GroupBackground = v);

            AddColor("Цвет заголовка / TextTitle", () => C.TextTitle, v => C.TextTitle = v);
            AddColor("Цвет заголовков групп / TextGroup", () => C.TextGroup, v => C.TextGroup = v);
            AddColor("Основной текст / TextPrimary", () => C.TextPrimary, v => C.TextPrimary = v);

            AddColor("Норма / ValueSafe", () => C.ValueSafe, v => C.ValueSafe = v);
            AddColor("Предупреждение / ValueWarn", () => C.ValueWarn, v => C.ValueWarn = v);
            AddColor("Критично / ValueCrit", () => C.ValueCrit, v => C.ValueCrit = v);

            AddColor("Фон полосы / BarBackground", () => C.BarBackground, v => C.BarBackground = v);
            AddColor("Низкий уровень / BarLow", () => C.BarLow, v => C.BarLow = v);
            AddColor("Средний уровень / BarMid", () => C.BarMid, v => C.BarMid = v);
            AddColor("Высокий уровень / BarHigh", () => C.BarHigh, v => C.BarHigh = v);

            AddSaveButton(pageColors);
        }

        // ============================================================

        // ============================================================
        private void AddSaveButton(Panel page)
        {
            float dpiScale = GetDpiScale();

            var btn = new Button
            {
                Text = "Сохранить тему",
                Width = (int)(200 * dpiScale),
                Height = (int)(40 * dpiScale),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Location = new Point((int)(10 * dpiScale), 0)
            };


            page.Layout += (sender, e) => {
                if (page.Controls.Contains(btn))
                {
                    btn.Top = page.ClientSize.Height - (int)(80 * dpiScale);
                }
            };

            btn.Click += (_, __) => SaveCurrentTheme();
            page.Controls.Add(btn);
        }

        private void SaveCurrentTheme()
        {
            if (_theme == null) return;

            try
            {
                ThemeFileService.SaveTheme(_currentThemeName, _theme);


                RefreshMainFormThemeMenu();


                var result = MessageBox.Show("Тема сохранена: " + _currentThemeName +
                    "\n\nПрименить эту тему сейчас?",
                    "Сохранено",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result == DialogResult.Yes)
                {
                    ApplyCurrentThemeToMainForm();
                    RefreshMainFormThemeMenu();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка сохранения:\n" + ex.Message,
                    "Ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        /// <summary>

        /// </summary>
        private void RefreshMainFormThemeMenu()
        {

            var mainForm = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
            if (mainForm != null)
            {

                mainForm.RebuildMenus();
            }
        }

        /// <summary>

        /// </summary>
        private void ApplyCurrentThemeToMainForm()
        {

            var mainForm = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
            if (mainForm != null)
            {

                var uiControllerField = typeof(MainForm).GetField("_ui",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var settingsField = typeof(MainForm).GetField("_cfg",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                if (uiControllerField != null && settingsField != null)
                {
                    var uiController = uiControllerField.GetValue(mainForm) as UIController;
                    var settings = settingsField.GetValue(mainForm) as Settings;

                    if (uiController != null && settings != null)
                    {

                        settings.Skin = _currentThemeName;
                        settings.Save();


                        uiController.ApplyTheme(_currentThemeName);

                    }
                }
            }
        }


        // ============================================================

        // ============================================================
        private void CmdNewTheme()
        {
            string name = InputBox("Введите имя новой темы:");
            if (string.IsNullOrWhiteSpace(name)) return;

            try
            {
                ThemeFileService.CreateTheme(name);
                LoadThemeList();
                lstThemes.SelectedItem = name;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void CmdRenameTheme()
        {
            if (_currentThemeName == "") return;

            string name = InputBox("Введите новое имя темы:", _currentThemeName);
            if (string.IsNullOrWhiteSpace(name)) return;

            try
            {
                ThemeFileService.RenameTheme(_currentThemeName, name);
                LoadThemeList();
                lstThemes.SelectedItem = name;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void CmdCopyTheme()
        {
            if (_currentThemeName == "") return;

            string name = InputBox("Имя копии темы:", _currentThemeName + "_copy");
            if (string.IsNullOrWhiteSpace(name)) return;

            try
            {
                ThemeFileService.DuplicateTheme(_currentThemeName, name);
                LoadThemeList();
                lstThemes.SelectedItem = name;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void CmdDeleteTheme()
        {
            if (_currentThemeName == "") return;

            if (MessageBox.Show($"Удалить тему «{_currentThemeName}»?", "Подтверждение",
                MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;

            try
            {
                ThemeFileService.DeleteTheme(_currentThemeName);
                LoadThemeList();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // ============================================================

        // ============================================================
        private string InputBox(string title, string defaultText = "")
        {
            float dpiScale = GetDpiScale();

            Form f = new Form
            {
                Text = title,
                Width = (int)(400 * dpiScale),
                Height = (int)(150 * dpiScale),
                StartPosition = FormStartPosition.CenterParent
            };

            TextBox tb = new TextBox
            {
                Left = (int)(20 * dpiScale),
                Top = (int)(20 * dpiScale),
                Width = (int)(340 * dpiScale),
                Text = defaultText
            };

            Button ok = new Button
            {
                Text = "ОК",
                Left = (int)(80 * dpiScale),
                Top = (int)(60 * dpiScale),
                Width = (int)(100 * dpiScale),
                Height = (int)(30 * dpiScale)
            };
            ok.Click += (_, __) => { f.DialogResult = DialogResult.OK; f.Close(); };

            Button cancel = new Button
            {
                Text = "Отмена",
                Left = (int)(180 * dpiScale),
                Top = (int)(60 * dpiScale),
                Width = (int)(100 * dpiScale),
                Height = (int)(30 * dpiScale)
            };
            cancel.Click += (_, __) => { f.DialogResult = DialogResult.Cancel; f.Close(); };

            f.Controls.Add(tb);
            f.Controls.Add(ok);
            f.Controls.Add(cancel);

            return f.ShowDialog() == DialogResult.OK ? tb.Text : "";
        }
    }
}