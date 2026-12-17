namespace Journal.Infrastructure.Email;

public sealed class SmtpEmailOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "Journal of AI Law and Human Rights";
    public string Security { get; set; } = "StartTls";
}
