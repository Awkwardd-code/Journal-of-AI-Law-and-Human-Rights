using System.Net.Sockets;
using System.Text.Encodings.Web;
using Journal.Application.Authentication;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Journal.Infrastructure.Email;

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly SmtpEmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<SmtpEmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task SendVerificationCodeAsync(
        string email,
        string firstName,
        string code,
        DateTime expiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        var safeName = HtmlEncoder.Default.Encode(firstName);
        var safeCode = HtmlEncoder.Default.Encode(code);
        var textName = string.IsNullOrWhiteSpace(firstName) ? "there" : firstName.Replace("\r", " ").Replace("\n", " ").Trim();
        var minutes = Math.Max(1, (int)Math.Ceiling((expiresAtUtc - DateTime.UtcNow).TotalMinutes));
        var textBody =
            $"Hello {textName},\n\nUse the one-time code below to verify your email address:\n\n{code}\n\n" +
            $"This code expires in about {minutes} minutes. If you did not request an account, you can ignore this message.";
        var htmlContent = $$"""
            <p style="margin:0 0 18px;color:#304154;font-size:16px;line-height:1.65;">Hello {{safeName}},</p>
            <p style="margin:0 0 22px;color:#526174;font-size:15px;line-height:1.7;">Use this one-time code to verify your email address and finish setting up your journal account.</p>
            <div style="margin:0 0 22px;padding:22px 18px;border:1px dashed #c7d7e7;border-radius:12px;background:#f3f7fb;text-align:center;">
                <p style="margin:0 0 8px;color:#64758a;font-size:11px;font-weight:700;letter-spacing:1.5px;text-transform:uppercase;">Your verification code</p>
                <p style="margin:0;color:#173b67;font-family:Arial,sans-serif;font-size:32px;font-weight:700;letter-spacing:7px;line-height:1.25;">{{safeCode}}</p>
            </div>
            <p style="margin:0 0 18px;color:#526174;font-size:14px;line-height:1.7;">This code expires in about <strong>{{minutes}} minutes</strong> and can only be used once.</p>
            <div style="padding:14px 16px;border-radius:10px;background:#f6f8fa;color:#667487;font-size:13px;line-height:1.65;">
                If you did not request an account, you can safely ignore this email. No account will be verified without the code.
            </div>
            """;
        return SendAsync(
            email,
            "Verify your email | Journal of AI Law and Human Rights",
            textBody,
            BuildHtmlEmail("Your one-time verification code is ready.", htmlContent),
            cancellationToken);
    }

    public Task SendPasswordResetAsync(
        string email,
        string firstName,
        string resetUrl,
        DateTime expiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        var safeName = HtmlEncoder.Default.Encode(firstName);
        var safeUrl = HtmlEncoder.Default.Encode(resetUrl);
        var textName = string.IsNullOrWhiteSpace(firstName) ? "there" : firstName.Replace("\r", " ").Replace("\n", " ").Trim();
        var expiryLabel = expiresAtUtc.ToUniversalTime().ToString(
            "MMMM d, yyyy 'at' h:mm tt 'UTC'",
            System.Globalization.CultureInfo.InvariantCulture);
        var textBody =
            $"Hello {textName},\n\nUse this secure link to choose a new password:\n{resetUrl}\n\n" +
            $"The link expires on {expiryLabel}. If you did not request a reset, ignore this email.";
        var htmlContent = $$"""
            <p style="margin:0 0 18px;color:#304154;font-size:16px;line-height:1.65;">Hello {{safeName}},</p>
            <p style="margin:0 0 24px;color:#526174;font-size:15px;line-height:1.7;">We received a request to reset the password for your journal account. Use the secure button below to choose a new one.</p>
            <p style="margin:0 0 24px;text-align:center;">
                <a href="{{safeUrl}}" style="display:inline-block;padding:14px 24px;border:1px solid #173b67;border-radius:8px;background:#173b67;color:#fff;font-size:15px;font-weight:700;line-height:1.3;text-decoration:none;">Reset your password</a>
            </p>
            <p style="margin:0 0 8px;color:#526174;font-size:14px;line-height:1.7;">This link expires on <strong>{{expiryLabel}}</strong>.</p>
            <p style="margin:0 0 8px;color:#667487;font-size:13px;line-height:1.65;">If the button does not work, copy and paste this address into your browser:</p>
            <p style="margin:0 0 22px;overflow-wrap:anywhere;color:#356fa5;font-size:12px;line-height:1.6;"><a href="{{safeUrl}}" style="color:#356fa5;overflow-wrap:anywhere;">{{safeUrl}}</a></p>
            <div style="padding:14px 16px;border-radius:10px;background:#f6f8fa;color:#667487;font-size:13px;line-height:1.65;">
                If you did not request a password reset, you can ignore this email. Your password will remain unchanged.
            </div>
            """;
        return SendAsync(
            email,
            "Reset your password | Journal of AI Law and Human Rights",
            textBody,
            BuildHtmlEmail("A secure link to reset your journal account password.", htmlContent),
            cancellationToken);
    }

    private static string BuildHtmlEmail(string preheader, string content)
    {
        var safePreheader = HtmlEncoder.Default.Encode(preheader);
        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Journal of AI Law and Human Rights</title>
            </head>
            <body style="margin:0;padding:0;background:#f1f5f9;color:#263443;font-family:Arial,Helvetica,sans-serif;">
                <div style="display:none;max-height:0;overflow:hidden;opacity:0;color:transparent;">{{safePreheader}}</div>
                <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="border-collapse:collapse;background:#f1f5f9;">
                    <tr>
                        <td align="center" style="padding:32px 14px;">
                            <table role="presentation" width="600" cellspacing="0" cellpadding="0" border="0" style="width:100%;max-width:600px;border-collapse:separate;border-spacing:0;">
                                <tr>
                                    <td style="padding:0 8px 18px;">
                                        <table role="presentation" cellspacing="0" cellpadding="0" border="0" style="border-collapse:collapse;">
                                            <tr>
                                                <td valign="middle" style="width:44px;height:44px;border-radius:10px;background:#173b67;color:#fff;font-size:12px;font-weight:700;letter-spacing:1px;text-align:center;">JLHR</td>
                                                <td valign="middle" style="padding-left:12px;color:#173b67;font-size:14px;font-weight:700;line-height:1.45;">
                                                    Journal of AI Law<br><span style="color:#526174;font-size:13px;font-weight:500;">&amp; Human Rights</span>
                                                </td>
                                            </tr>
                                        </table>
                                    </td>
                                </tr>
                                <tr>
                                    <td style="padding:32px 34px;border:1px solid #e1e8ef;border-radius:14px;background:#fff;">
                                        {{content}}
                                    </td>
                                </tr>
                                <tr>
                                    <td style="padding:20px 10px 0;color:#718096;font-size:12px;line-height:1.65;text-align:center;">
                                        Journal of AI Law and Human Rights<br>
                                        Research. Ethics. Humanity.<br>
                                        This is an automated account message. Please do not reply.
                                    </td>
                                </tr>
                            </table>
                        </td>
                    </tr>
                </table>
            </body>
            </html>
            """;
    }

    private async Task SendAsync(
        string email,
        string subject,
        string textBody,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) ||
            _options.Port is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(_options.FromAddress))
        {
            throw new EmailDeliveryException("Email delivery is not configured.");
        }

        var message = new MimeMessage();
        try
        {
            message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
            message.To.Add(MailboxAddress.Parse(email));
        }
        catch (FormatException exception)
        {
            throw new EmailDeliveryException("Email delivery configuration or recipient is invalid.", exception);
        }

        message.Subject = subject;
        message.Body = new BodyBuilder
        {
            TextBody = textBody,
            HtmlBody = htmlBody
        }.ToMessageBody();

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(
                _options.Host,
                _options.Port,
                ParseSecurity(_options.Security),
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(_options.Username))
            {
                await client.AuthenticateAsync(_options.Username, _options.Password, cancellationToken);
            }

            await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception) when (IsDeliveryException(exception))
        {
            _logger.LogError(
                "SMTP delivery failed ({Operation}, {ExceptionType}).",
                subject.StartsWith("Verify", StringComparison.Ordinal) ? "verification" : "password-reset",
                exception.GetType().Name);
            throw new EmailDeliveryException("The email provider could not deliver the message.", exception);
        }
    }

    private static SecureSocketOptions ParseSecurity(string security) =>
        security.Trim().ToLowerInvariant() switch
        {
            "sslonconnect" => SecureSocketOptions.SslOnConnect,
            "starttlswhenavailable" => SecureSocketOptions.StartTlsWhenAvailable,
            "none" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls
        };

    private static bool IsDeliveryException(Exception exception) =>
        exception is SmtpCommandException or
            SmtpProtocolException or
            ServiceNotConnectedException or
            ServiceNotAuthenticatedException or
            IOException or
            SocketException or
            TimeoutException or
            System.Security.Authentication.AuthenticationException or
            MailKit.Security.AuthenticationException;
}
