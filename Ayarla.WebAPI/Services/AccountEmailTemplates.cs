using System.Net;

namespace Ayarla.WebAPI.Services;

public static class AccountEmailTemplates
{
    public static AccountEmailMessage Create(string recipient, string template, string? token, string clientBaseUrl)
    {
        var origin = clientBaseUrl.TrimEnd('/'); // Validated at startup, never taken from the request's Host header.
        var accountLink = $"{origin}/account-link?purpose={Uri.EscapeDataString(template)}&token={Uri.EscapeDataString(token ?? string.Empty)}";
        var invitationLink = $"{origin}/trust-center?invitationToken={Uri.EscapeDataString(token ?? string.Empty)}";
        if (template == "password-reset-code" && (token is null || token.Length != 6 || token.Any(c => c is < '0' or > '9')))
            throw new ArgumentException("A six-digit recovery code is required.", nameof(token));
        var (subject, body, action, label) = template switch
        {
            "verify-email" => ("Ayarla e-posta doğrulaması",
                $"Ayarla'ya hoş geldin. E-posta adresini doğrulamak için bağlantıyı aç ve işlemi onayla:\n{accountLink}\n\nBağlantı tek kullanımlıktır ve 24 saat geçerlidir. Bu hesabı sen oluşturmadıysan bu e-postayı yok say.",
                accountLink, "E-postamı doğrula"),
            "password-reset-code" => ("Ayarla şifre sıfırlama kodun",
                $"Şifre sıfırlama kodun: {token}\n\nKodu, isteği başlattığın Ayarla ekranında gir. Kod 10 dakika geçerlidir ve tek kullanımlıktır. Doğrulamadan sonra yeni şifreni belirleyebilirsin.\n\nBu isteği sen başlatmadıysan hiçbir işlem yapmana gerek yok. Kodunu kimseyle paylaşma; Ayarla bu kodu mesaj veya telefon yoluyla istemez.",
                (string?)null, (string?)null),
            "reset-password" => ("Ayarla şifre sıfırlama",
                $"Şifreni yenile: {accountLink}\nBağlantı tek kullanımlıktır ve 30 dakika geçerlidir. Bu isteği sen yapmadıysan yok say.",
                accountLink, "Şifremi yenile"),
            "employee-invitation" => ("Ayarla çalışan daveti",
                $"İşletme davetini Ayarla hesabına giriş yaparak incele: {invitationLink}\nDavet 24 saat geçerlidir. Kabul etmeden üyelik oluşturulmaz.",
                invitationLink, "Daveti incele"),
            "password-changed" => ("Ayarla şifren değiştirildi",
                "Hesap şifren değiştirildi ve önceki oturumlar kapatıldı. Bu işlem sana ait değilse Ayarla giriş ekranındaki Şifremi unuttum seçeneğiyle hesabını kurtar. Etkin MFA yöntemi şifre sıfırlamasıyla kaldırılmaz.",
                $"{origin}/sign-in", "Ayarla'yı aç"),
            "mfa-changed" => ("Ayarla güvenlik yöntemin değişti",
                "Doğrulayıcı uygulama kuruldu ve eski oturumlar kapatıldı. Bu işlem sana ait değilse hesabının güvenliğini kontrol et ve destek ekibine ulaş.",
                $"{origin}/sign-in", "Ayarla'yı aç"),
            _ => throw new ArgumentException("Unknown account email template.", nameof(template))
        };
        static string Encode(string value) => WebUtility.HtmlEncode(value);
        var button = action is null ? string.Empty : $"<p><a href=\"{Encode(action)}\" style=\"display:inline-block;background:#0b7564;color:#fff;padding:14px 22px;text-decoration:none;border-radius:8px\">{Encode(label!)} </a></p>";
        var code = template == "password-reset-code" ? $"<p style=\"font-size:32px;font-weight:bold;letter-spacing:8px;color:#0b7564\">{Encode(token!)}</p>" : string.Empty;
        var html = $"""
            <!doctype html><html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;background:#f5f7f5;font-family:Arial,sans-serif;color:#172a24">
            <main style="max-width:560px;margin:32px auto;padding:32px;background:#fff;border-radius:16px">
            <p style="font-size:24px;font-weight:bold;color:#0b7564">ayarla</p><h1 style="font-size:22px">{Encode(subject)}</h1>
            {code}<p style="line-height:1.7;overflow-wrap:anywhere">{Encode(body).Replace("\n", "<br>")}</p>{button}
            <hr style="border:0;border-top:1px solid #dae5df"><p style="font-size:12px;color:#546760">Bu otomatik bir hesap güvenliği e-postasıdır. Şifreni ve doğrulama kodlarını kimseyle paylaşma.</p>
            </main></body></html>
            """;
        return new(recipient, subject, body, html);
    }
}
