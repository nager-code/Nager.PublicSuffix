using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nager.PublicSuffix;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.TestConsole;
using System.Diagnostics;
using System.Text;

// Required on Windows for the domain with an umlaut
Console.OutputEncoding = Encoding.UTF8;

string[] knownDomains =
[
    "google.com",
    "mail.google.com",
    "www.microsoft.com",
    "www.volkswagen.de",
    "en.wikipedia.org",
    "www.amazon.co.uk",
    "www.yahoo.co.jp",
    "www.münchen.de",
    "dotnet.github.io",
];

(string Input, string Description)[] validationExamples =
[
    ("www.google.com", "Domain with subdomain"),
    ("google.com", "Domain without subdomain"),
    ("google.com.", "Trailing dot is allowed"),
    ("com", "Only a top level domain"),
    ("co.uk", "Only a public suffix"),
    ("localhost", "Single label, not part of the list"),
    ("google.unlisted", "Top level domain is not part of the list"),
    ("www..google.com", "Empty label"),
    ("192.168.0.1", "IP address"),
    ("test@google.com", "Email address"),
    ("https://www.google.com", "Url, only Parse accepts it"),
];

IConfiguration configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Nager:PublicSuffix:DataUrl", "https://publicsuffix.org/list/public_suffix_list.dat"),
        //new("Nager:PublicSuffix:TldRuleDivisionFilter", "ICANNOnly"),
    ])
    .Build();

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.SetMinimumLevel(LogLevel.Warning);
    builder.AddConsole();
});

using var httpClient = new HttpClient();
using var simpleHttpRuleProvider = new SimpleHttpRuleProvider();

IRuleProvider[] ruleProviders =
[
    new CachedHttpRuleProvider(loggerFactory.CreateLogger<CachedHttpRuleProvider>(), configuration, new LocalFileSystemCacheProvider(), httpClient),
    simpleHttpRuleProvider,
    new LocalFileRuleProvider(Path.Combine(AppContext.BaseDirectory, "public_suffix_list.dat")),
];

var loadedRuleProvider = await LoadRulesAsync();
if (loadedRuleProvider is null)
{
    return;
}

var domainParser = new DomainParser(loadedRuleProvider);

ShowKnownDomains();
ShowValidation();

async Task<IRuleProvider?> LoadRulesAsync()
{
    IRuleProvider? firstLoadedRuleProvider = null;
    var table = new ConsoleTable("Rule provider", "Loaded", "Duration", "Error");

    foreach (var ruleProvider in ruleProviders)
    {
        var stopwatch = Stopwatch.StartNew();
        string? error = null;

        try
        {
            await ruleProvider.BuildAsync(ignoreCache: true);
            firstLoadedRuleProvider ??= ruleProvider;
        }
        catch (RuleLoadException exception)
        {
            error = exception.Message;
        }

        table.AddRow(ruleProvider.GetType().Name, error is null, $"{stopwatch.ElapsedMilliseconds} ms", error);
    }

    // The console logger writes in the background, Dispose waits for its messages so they are not in the middle of a table
    loggerFactory.Dispose();

    table.Write("Load the rules");

    return firstLoadedRuleProvider;
}

void ShowKnownDomains()
{
    var table = new ConsoleTable("Input", "Subdomain", "Domain", "TLD", "Registrable domain", "Part of the list");

    foreach (var knownDomain in knownDomains)
    {
        var domainInfo = domainParser.Parse(knownDomain);

        table.AddRow(
            knownDomain,
            domainInfo?.Subdomain,
            domainInfo?.Domain,
            domainInfo?.TopLevelDomain,
            domainInfo?.RegistrableDomain,
            domainInfo?.TopLevelDomainRule.Division);
    }

    table.Write($"Parse known domains (rules of {loadedRuleProvider.GetType().Name})");
}

void ShowValidation()
{
    var table = new ConsoleTable("Input", "Valid", "Description");

    foreach (var (input, description) in validationExamples)
    {
        table.AddRow(input, domainParser.IsValidDomain(input), description);
    }

    table.Write("Check with IsValidDomain");
}
