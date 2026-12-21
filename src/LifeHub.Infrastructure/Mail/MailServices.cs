using LifeHub.Core.Mail;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.Mail;

public static class MailServices
{
    /// <summary>
    /// The one mail link (decision 080): the owner's Gmail when Mail:Imap:User and AppPassword are set,
    /// sample mail in the demo, and otherwise a mailbox that says it isn't set up.
    /// </summary>
    public static IServiceCollection AddMail(this IServiceCollection services, IConfiguration configuration, LifeHubOptions app)
    {
        var options = new MailOptions();
        configuration.GetSection(MailOptions.SectionName).Bind(options);
        services.AddSingleton(options);
        if (app.Demo) services.AddSingleton<IMailbox, SampleMailbox>();
        else if (options.IsConfigured) services.AddSingleton<IMailbox>(sp => new ImapMailbox(options, sp.GetRequiredService<ILogger<ImapMailbox>>()));
        else services.AddSingleton<IMailbox, NoMailbox>();
        return services;
    }
}
