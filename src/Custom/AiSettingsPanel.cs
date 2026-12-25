using System.Drawing;
using System.Diagnostics;

namespace UaSwitch;

internal static class AiSettingsPanel
{
    internal static void Build(FlowLayoutPanel flow, AiRewriteOptions live, Action changed)
    {
        const int width = 450;
        var draft = live.Copy();
        Label LabelOf(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(3, 8, 3, 3) };
        void Label(string text) => flow.Controls.Add(LabelOf(text));
        CheckBox Check(string text, bool value)
        {
            var c = new CheckBox { Text = text, Checked = value, AutoSize = true, MaximumSize = new Size(width, 0) };
            flow.Controls.Add(c); return c;
        }
        Button Btn(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(0, 30) };

        var enabled = Check("Увімкнути функції ШІ (Google Gemini)", draft.Enabled);
        var auto = Check("Показувати кнопку ШІ біля виділеного тексту", draft.ShowOnSelection);
        var preview = Check("Перед заміною показувати результат", draft.Preview);
        Label("Гаряча клавіша: Ctrl+Alt+Shift+G. Текст надсилається Google лише після вибору дії або кліку в режимі прямої генерації.");
        Label("Ключ Google API");
        var key = new TextBox { Width = width, UseSystemPasswordChar = true, MaxLength = 256 };
        try { key.Text = AiKeyStore.Read(); }
        catch { Label("Не вдалося прочитати збережений ключ. Введіть його повторно."); }
        flow.Controls.Add(key);
        var link = new LinkLabel { Text = "Отримати ключ у Google AI Studio", AutoSize = true };
        link.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("https://aistudio.google.com/apikey") { UseShellExecute = true }); }
            catch { }
        };
        flow.Controls.Add(link);
        Label("Ключ зберігається локально, зашифрований Windows. Не використовуйте ШІ для паролів та конфіденційних даних.");
        Label("Модель Gemini (можна змінити)");
        var model = new TextBox { Width = width, Text = draft.Model, MaxLength = 81 };
        flow.Controls.Add(model);
        Label("Дія основної кнопки");
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
        mode.Items.AddRange(new object[] { "Показувати список варіантів", "Одразу виконувати основний варіант" });
        mode.SelectedIndex = draft.Direct ? 1 : 0;
        flow.Controls.Add(mode);
        Label("Варіанти перегенерації (★ — основний)");
        var list = new ListBox { Width = width, Height = 116 };
        flow.Controls.Add(list);
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        Button add = Btn("+ Додати"), remove = Btn("Видалити"), primary = Btn("★ Основний");
        row.Controls.AddRange(new Control[] { add, remove, primary }); flow.Controls.Add(row);
        Label("Назва кнопки");
        var name = new TextBox { Width = width, MaxLength = 70 }; flow.Controls.Add(name);
        Label("Інструкція для ШІ");
        var prompt = new TextBox { Width = width, Height = 88, Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = 4000 };
        flow.Controls.Add(prompt);
        var status = LabelOf(""); flow.Controls.Add(status);
        var save = Btn("Зберегти налаштування ШІ"); flow.Controls.Add(save);
        var test = Btn("Перевірити ключ (тестова фраза)"); flow.Controls.Add(test);
        test.Click += async (_, _) =>
        {
            test.Enabled = false;
            status.Text = "Надсилаємо тестову фразу до Google…";
            try
            {
                var result = await GeminiRewriteClient.RewriteAsync(key.Text.Trim(), model.Text.Trim(),
                    "Виправ орфографію.", "Пиривіт!", CancellationToken.None);
                if (!status.IsDisposed) status.Text = "Ключ працює. Отримано відповідь від Gemini.";
            }
            catch (AiRewriteException ex) { if (!status.IsDisposed) status.Text = ex.Message; }
            catch { if (!status.IsDisposed) status.Text = "Не вдалося перевірити ключ."; }
            finally { if (!test.IsDisposed) test.Enabled = true; }
        };
        int selected = -1;
        bool refreshing = false;
        void Commit()
        {
            if (selected < 0 || selected >= draft.Presets.Count) return;
            draft.Presets[selected].Name = name.Text.Trim();
            draft.Presets[selected].Prompt = prompt.Text.Trim();
        }
        string Display(int i) => (i == draft.DefaultPresetIndex ? "★ " : "    ") + draft.Presets[i].Name;
        void Refresh(int index)
        {
            refreshing = true;
            list.Items.Clear();
            for (int i = 0; i < draft.Presets.Count; i++) list.Items.Add(Display(i));
            selected = index >= 0 && index < draft.Presets.Count ? index : -1;
            list.SelectedIndex = selected;
            name.Enabled = prompt.Enabled = remove.Enabled = primary.Enabled = selected >= 0;
            name.Text = selected >= 0 ? draft.Presets[selected].Name : "";
            prompt.Text = selected >= 0 ? draft.Presets[selected].Prompt : "";
            add.Enabled = draft.Presets.Count < AiRewriteOptions.MaxPresets;
            refreshing = false;
        }
        list.SelectedIndexChanged += (_, _) =>
        {
            if (refreshing) return;
            int next = list.SelectedIndex;
            Commit(); Refresh(next);
        };
        name.TextChanged += (_, _) =>
        {
            if (refreshing || selected < 0) return;
            draft.Presets[selected].Name = name.Text.Trim();
            refreshing = true; list.Items[selected] = Display(selected); list.SelectedIndex = selected; refreshing = false;
        };
        add.Click += (_, _) =>
        {
            Commit();
            draft.Presets.Add(new AiPreset { Name = "Новий варіант", Prompt = "Перепиши текст, зберігаючи його зміст." });
            Refresh(draft.Presets.Count - 1); name.Focus(); name.SelectAll();
        };
        remove.Click += (_, _) =>
        {
            if (selected < 0) return;
            int index = selected;
            draft.Presets.RemoveAt(index);
            if (draft.DefaultPresetIndex > index) draft.DefaultPresetIndex--;
            draft.DefaultPresetIndex = Math.Max(0, Math.Min(draft.DefaultPresetIndex, draft.Presets.Count - 1));
            Refresh(Math.Min(index, draft.Presets.Count - 1));
        };
        primary.Click += (_, _) =>
        {
            if (selected < 0) return;
            Commit(); draft.DefaultPresetIndex = selected; Refresh(selected);
        };
        save.Click += (_, _) =>
        {
            Commit();
            draft.Enabled = enabled.Checked; draft.ShowOnSelection = auto.Checked;
            draft.Model = model.Text.Trim(); draft.Direct = mode.SelectedIndex == 1; draft.Preview = preview.Checked;
            string apiKey = key.Text.Trim();
            if (!draft.Valid() || apiKey.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) || (draft.Enabled && apiKey.Length == 0))
            {
                status.Text = "Перевірте ключ, модель, назви та інструкції. Для увімкнення потрібен хоча б один варіант.";
                return;
            }
            try
            {
                AiKeyStore.Save(apiKey);
                draft.Save(); live.Assign(draft); changed();
                status.Text = "Збережено. Зміни діють одразу.";
            }
            catch { status.Text = "Не вдалося зберегти налаштування або ключ."; }
        };
        Refresh(draft.Presets.Count > 0 ? 0 : -1);
    }
}
