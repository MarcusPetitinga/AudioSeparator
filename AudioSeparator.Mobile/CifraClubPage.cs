using System.Globalization;
using System.Text;

namespace AudioSeparator.Mobile;

public sealed class CifraClubPage : ContentPage
{
    public CifraClubPage(string song, string artist)
    {
        Title = "Cifra Club";
        BackgroundColor = Color.FromArgb("#121212");
        var url = BuildUrl(song, artist);
        var browserButton = new Button { Text = "Abrir opções oficiais e baixar no Cifra Club" };
        browserButton.Clicked += async (_, _) => await Launcher.Default.OpenAsync(url);

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(12),
            Spacing = 10,
            Children =
            {
                new Label { Text = $"Cifra: {song} — {artist}", TextColor = Colors.White, FontSize = 18 },
                new Label { Text = "A cifra é carregada do Cifra Club. Use as opções oficiais do site para salvar ou baixar.", TextColor = Colors.LightGray },
                browserButton,
                new WebView { Source = url, VerticalOptions = LayoutOptions.Fill, HorizontalOptions = LayoutOptions.Fill }
            }
        };
    }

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
