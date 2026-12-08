# Nager.PublicSuffix (PSL)

With so many different endings for domain names, it's hard to know if they're valid or not. This project uses a list from **publicsuffix.org**, which keeps track of all the common endings like `.com` or `.org`. It checks domain names against this list to see if they're okay. Then, it splits the domain into three parts: the ending (like .com), the main part (like google), and any subparts (like www). You can find the list on GitHub under [publicsuffix list repository](https://github.com/publicsuffix/list).

## Features
- High performance
- CacheProvider
- Async support
- Hot reload of rule data

## Use cases

- Cookie restriction for browsers
- Domain highlighting in the URL bar of browsers
- DMARC E-Mail Security
- Certificate requests (ACME)
- Determining Valid Wildcard Certificates
- Two-factor authentication (FIDO)

## Parts of a Domain

| Fully Qualified Domain Name (FQDN) | Top Level Domain (TLD)  | Domain     | Subdomain |
|---------------------------- | ------------------------------ | ---------- | --------- |
| blog.google.com             | com                            | google     | blog      |
| 22.cn                       | cn                             | 22         |           |
| www.volkswagen.de           | de                             | volkswagen | www       |
| www.amazon.co.uk            | co.uk                          | amazon     | www       |
| www.wikipedia.org           | org                            | wikipedia  | www       |

## Installation
The package is available on [NuGet](https://www.nuget.org/packages/Nager.PublicSuffix)
```powershell
PM> install-package Nager.PublicSuffix
```
## Usage Examples


### Automatic rule provider

Automatically downloads the public suffix list:

```cs
var ruleProvider = new SimpleHttpRuleProvider();
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("sub.test.co.uk");
```

### Analyze domain
```cs
var ruleProvider = new LocalFileRuleProvider("public_suffix_list.dat");
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("sub.test.co.uk");
//domainInfo.Domain = "test";
//domainInfo.FullyQualifiedDomainName = "sub.test.co.uk";
//domainInfo.RegistrableDomain = "test.co.uk";
//domainInfo.Subdomain = "sub";
//domainInfo.TopLevelDomain = "co.uk";
```

### Check is a valid domain
```cs
var ruleProvider = new LocalFileRuleProvider("public_suffix_list.dat");
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var isValid = domainParser.IsValidDomain("sub.test.co.uk");
```

### Top level domains that are not part of the list
`Parse` follows the algorithm of the Public Suffix List and passes the official [test vectors](https://github.com/publicsuffix/list/blob/main/tests/test_psl.txt). If no rule matches, the implicit rule `*` prevails and the last label is the top level domain. `IsValidDomain` and `TryParse` only accept top level domains that are part of the list.
```cs
var domainInfo = domainParser.Parse("sub.test.unlisted");
//domainInfo.RegistrableDomain = "test.unlisted";
//domainInfo.TopLevelDomain = "unlisted";
//domainInfo.TopLevelDomainRule.Name = "*";

var isValid = domainParser.IsValidDomain("sub.test.unlisted");
//isValid = false;
```

### Public suffix as input

A domain that is a public suffix itself has no registrable domain. `TopLevelDomain` contains the public suffix in the notation of the input, the matching rule is available via `TopLevelDomainRule`.

```cs
var domainInfo = domainParser.Parse("essex.sch.uk");
//domainInfo.FullyQualifiedDomainName = "essex.sch.uk";
//domainInfo.TopLevelDomain = "essex.sch.uk";
//domainInfo.TopLevelDomainRule.Name = "*.sch.uk";
//domainInfo.RegistrableDomain = null;
```

### Invalid domains

`Parse` returns `null` for an input that is not a valid domain, for example an empty label (`sub..example.com`), invalid characters or an ip address. It does not throw an exception for such an input, `TryParse` and `IsValidDomain` return `false`.

The input of `Parse(string)` must be a domain. A host with port or path (`example.com:80`, `example.com/path`) or an email address (`user@example.com`) is not a domain and gives `null`. For an url use `Parse(Uri)`, the default `UriDomainNormalizer` also accepts a string that starts with `http://` or `https://` and uses its host.

A single trailing dot (`example.com.`) is removed. The label separators of IDNA (`。`, `．` and `｡`) are handled like a dot, `example。com` gives `example.com`.

### asp.net Intergration
```cs
// after -> var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient(); //Required for CachedHttpRuleProvider
builder.Services.AddSingleton<ICacheProvider, LocalFileSystemCacheProvider>();
builder.Services.AddSingleton<IRuleProvider, CachedHttpRuleProvider>();
builder.Services.AddSingleton<IDomainParser, DomainParser>();

// after -> var app = builder.Build();
var ruleProvider = app.Services.GetService<IRuleProvider>();
if (ruleProvider != null)
{
    await ruleProvider.BuildAsync();
}

// minimal api
app.MapGet("/DomainInfo/{domain}", (string domain, IDomainParser domainParser) =>
{
    var domainInfo = domainParser.Parse(domain);
    return domainInfo;
})
.WithName("DomainInfo")
.WithOpenApi();
```

### Console App Integration
```cs
var httpClient = new HttpClient();
var cacheProvider = new Nager.PublicSuffix.RuleProviders.CacheProviders.LocalFileSystemCacheProvider();
var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);
var domainInfo = domainParser.Parse("example.com");
```

### Handle a failure on loading the rules

`BuildAsync` throws a `RuleLoadException` if the rules cannot be loaded (source not available, no rule or an invalid rule in the data), the cause is available via `InnerException`. Rules of a previous successful call are kept.

```cs
try
{
    await ruleProvider.BuildAsync();
}
catch (RuleLoadException exception)
{
    //exception.Message = "Cannot load file from https://publicsuffix.org/list/public_suffix_list.dat StatusCode:503"
}
```

The `CachedHttpRuleProvider` validates a download before it is stored in the cache, an error page of a proxy or an empty response never replaces the cached list.

If the download fails and no rules are loaded yet (start of the application while the server is not available), the `CachedHttpRuleProvider` uses the expired list of the cache and logs a warning, `BuildAsync` does not throw in this case. With `ignoreCache: true` or with rules of a previous call the failure is always reported with a `RuleLoadException`.

### Use only ICANN Rules
```cs
var ruleProvider = new SimpleHttpRuleProvider(tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("sub.test.co.uk");
```
