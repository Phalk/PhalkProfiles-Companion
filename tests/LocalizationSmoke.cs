using System;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using PhalkProfilesStandalone;
static class LocalizationSmoke
{
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    [STAThread] static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "phalk-language-test-" + Guid.NewGuid().ToString("N"));
        try {
            Localization.Initialize(root, CultureInfo.GetCultureInfo("en-US"));
            Check(Localization.Preference == "system" && !Localization.IsPortuguese, "English system default failed");
            Check(Localization.T("Visão geral") == "Overview", "English translation missing");
            using (var panel = new Panel()) {
                var label = new Label { Text = "Jogos detectados" }; var input = new TextBox { Text = "Senha" };
                var list = new ListView(); list.Columns.Add("Jogo"); panel.Controls.Add(label); panel.Controls.Add(input); panel.Controls.Add(list);
                Localization.Apply(panel);
                Check(label.Text == "Detected games" && list.Columns[0].Text == "Game", "controls not translated");
                Check(input.Text == "Senha", "user input was translated");
            }
            Check(Localization.TranslateDynamic("Monitorando possíveis saves de My Game.") == "Monitoring possible saves for My Game.", "dynamic text translation failed");
            Localization.Set("pt-BR"); Localization.Initialize(root, CultureInfo.GetCultureInfo("en-US"));
            Check(Localization.Preference == "pt-BR" && Localization.IsPortuguese, "Portuguese preference was not persisted");
            Check(Localization.T("Configure save paths first.") == "Configure os caminhos dos saves primeiro.", "backend error translation missing");
            Localization.Set("en"); Localization.Initialize(root, CultureInfo.GetCultureInfo("pt-BR"));
            Check(!Localization.IsPortuguese && Localization.Preference == "en", "explicit English was not persisted");
            Localization.Set("system"); Localization.Initialize(root, CultureInfo.GetCultureInfo("pt-PT"));
            Check(Localization.IsPortuguese && Localization.Preference == "system", "Portuguese system language failed");
            Localization.Initialize(root, CultureInfo.GetCultureInfo("es-ES"));
            Check(!Localization.IsPortuguese, "unsupported system language fallback failed");
            Console.WriteLine("System language, fallback, persistence, translations and user input passed.");
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
