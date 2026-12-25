using System.Globalization;
using System.Text;

namespace AudioSeparator.Mobile;

public sealed class CifraClubPage : ContentPage
{
    public CifraClubPage(string song, string artist, string provider = "cifraclub")
    {
        var useVagalume = string.Equals(provider, "vagalume", StringComparison.OrdinalIgnoreCase);
        var providerName = useVagalume ? "Vagalume" : "Cifra Club";
        Title = providerName;
        BackgroundColor = Color.FromArgb("#121212");
        var url = useVagalume ? BuildVagalumeSearchUrl(song, artist) : BuildUrl(song, artist);
        var browserButton = new Button { Text = $"Abrir página oficial no navegador ({providerName})" };
        browserButton.Clicked += async (_, _) => await Launcher.Default.OpenAsync(url);
        var status = new Label { Text = "Carregando página oficial...", TextColor = Colors.LightGray, FontSize = 12 };
        var webView = new WebView { Source = url, VerticalOptions = LayoutOptions.Fill, HorizontalOptions = LayoutOptions.Fill };
        webView.Navigated += (_, args) =>
        {
            status.Text = args.Result == WebNavigationResult.Success
                ? "Página oficial carregada. Se o conteúdo estiver bloqueado, abra no navegador."
                : "O site não permitiu exibir a página incorporada. Abra a página oficial no navegador.";
        };

        var header = new VerticalStackLayout
        {
            Padding = new Thickness(12, 12, 12, 0),
            Spacing = 6,
            Children =
            {
                new Label { Text = $"Letra/cifra: {song} — {artist}", TextColor = Colors.White, FontSize = 18 },
                new Label { Text = $"A página é carregada do {providerName}. Disponibilidade de letras, acordes e download depende do site.", TextColor = Colors.LightGray },
                browserButton,
                status
            }
        };
        var layout = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        layout.Add(header, 0, 0);
        layout.Add(webView, 0, 1);
        Content = layout;
    }

    private static string BuildVagalumeSearchUrl(string song, string artist) =>
        $"https://www.vagalume.com.br/search.php?q={Uri.EscapeDataString($"{song} {artist}")}";

    private static string BuildUrl(string song, string artist)
    {
        var artistSlug = CreateSlug(artist);
        var songSlug = CreateSlug(song);
        return $"https://www.cifraclub.com.br/{artistSlug}/{songSlug}/";
    }

    private static string CreateSlug(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD).ToLowerInvariant();
        var builder = new StringBuilder();
        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            if (character is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(character);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }
        return builder.ToString().Trim('-');
    }
}
