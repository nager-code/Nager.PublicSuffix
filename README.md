# Nager.PublicSuffix (PSL)

With so many different endings for domain names, it's hard to know if they're valid or not. This project uses a list from **publicsuffix.org**, which keeps track of all the common endings like `.com` or `.org`. It checks domain names against this list to see if they're okay. Then, it splits the domain into three parts: the ending (like .com), the main part (like google), and any subparts (like www). You can find the list on GitHub under [publicsuffix list repository](https://github.com/publicsuffix/list).

## Features

- High performance, a domain is parsed in less than one microsecond ([benchmark](#performance))
- Follows the algorithm of the Public Suffix List and passes the official [test vectors](https://github.com/publicsuffix/list/blob/main/tests/test_psl.txt)
- Loads the list from the web (with or without a cache), from a local file or from your own rules
- Filter for the ICANN or the private part of the list
- Supports internationalized domain names in unicode and punycode notation and converts them to their canonical form like a browser ([UTS #46](#internationalized-domain-names))
- Own Unicode tables, the result does not depend on the operating system or its Unicode data (ICU)
- Async support
- Hot reload of rule data
- Targets .NET Standard 2.0, .NET Standard 2.1 and .NET 10
- Compatible with trimming and Native AOT (.NET 10)

## Use Cases

- Cookie restriction for browsers
- Domain highlighting in the URL bar of browsers
- DMARC E-Mail Security
- Certificate requests (ACME)
- Determining Valid Wildcard Certificates
- Two-factor authentication (FIDO)

## Parts of a Domain

| Fully Qualified Domain Name (FQDN) | Top Level Domain (TLD) | Domain     | Subdomain | Registrable Domain |
| ---------------------------------- | ---------------------- | ---------- | --------- | ------------------ |
| blog.google.com                    | com                    | google     | blog      | google.com         |
| 22.cn                              | cn                     | 22         |           | 22.cn              |
| www.volkswagen.de                  | de                     | volkswagen | www       | volkswagen.de      |
| www.amazon.co.uk                   | co.uk                  | amazon     | www       | amazon.co.uk       |
| www.wikipedia.org                  | org                    | wikipedia  | www       | wikipedia.org      |

## Installation

The package is available on [NuGet](https://www.nuget.org/packages/Nager.PublicSuffix).

```
dotnet add package Nager.PublicSuffix
```

## Quick Start

A rule provider loads the public suffix list, the domain parser uses the rules of the provider.

```cs
using Nager.PublicSuffix;
using Nager.PublicSuffix.RuleProviders;

using var ruleProvider = new SimpleHttpRuleProvider();
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("sub.test.co.uk");
//domainInfo.FullyQualifiedDomainName = "sub.test.co.uk";
//domainInfo.RegistrableDomain = "test.co.uk";
//domainInfo.TopLevelDomain = "co.uk";
//domainInfo.Domain = "test";
//domainInfo.Subdomain = "sub";
```

`BuildAsync` must be called once before the first domain is parsed, otherwise `Parse` throws an `InvalidOperationException`.

## Rule Providers

| Rule provider            | Source of the rules                                                   |
| ------------------------ | --------------------------------------------------------------------- |
| `SimpleHttpRuleProvider` | Downloads the list on every call of `BuildAsync`                      |
| `CachedHttpRuleProvider` | Downloads the list and stores it in a cache, for example in a file    |
| `LocalFileRuleProvider`  | Reads the list from a local file, no network access is required       |
| `StaticRuleProvider`     | Uses the rules that you pass to the constructor, for example in tests |

### Download the List With a Cache

The `CachedHttpRuleProvider` downloads the list only if the cache is empty or expired. The `LocalFileSystemCacheProvider` stores the list in the file `publicsuffixcache.dat`, it expires after one day. File name, directory and time to live can be changed via the constructor.

```cs
var httpClient = new HttpClient();
var cacheProvider = new LocalFileSystemCacheProvider(cacheTimeToLive: TimeSpan.FromDays(7));
var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);
var domainInfo = domainParser.Parse("example.com");
```

The default directory of the cache file is `Nager.PublicSuffix` in the local application data of the user, it is created with the first download.

| Operating system | Default directory                                  |
| ---------------- | -------------------------------------------------- |
| Windows          | `%LOCALAPPDATA%\Nager.PublicSuffix`                |
| Linux            | `~/.local/share/Nager.PublicSuffix`                |
| macOS            | `~/Library/Application Support/Nager.PublicSuffix` |

The cache file is trusted, everyone who can write it controls the rules of the `DomainParser`. A directory that you pass via `cachePath` must exist and should only be writable for the user of the application, do not use a directory that is shared with other users. If the directory is not writable, the rules are loaded anyway: a warning is logged and the list is downloaded with every call of `BuildAsync`.

A download is validated before it is stored in the cache. An error page of a proxy or an empty response never replaces the cached list.

### Use a Local File

```cs
var ruleProvider = new LocalFileRuleProvider("public_suffix_list.dat");
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);
```

A file without a rule is not valid, like an empty download: an empty file, a file with only comments or a file whose rules are all removed by the `TldRuleDivisionFilter` fails with a `RuleLoadException`.

### Use Your Own Rules

The rules of the `StaticRuleProvider` are available immediately, a call of `BuildAsync` is not required.

```cs
var ruleProvider = new StaticRuleProvider(new[]
{
    new TldRule("com"),
    new TldRule("co.uk"),
    new TldRule("*.ck"),
    new TldRule("!www.ck")
});

var domainParser = new DomainParser(ruleProvider);
```

A rule is converted to the [canonical form](#canonical-form) like a domain. A rule in punycode (`xn--55qx5d.cn`) or with upper case, fullwidth letters or combining marks matches the same domains as the rule in its canonical form (`公司.cn`), `TldRule.Name` contains this form. A rule that IDNA does not allow, for example a rule with invalid punycode, is rejected with a `FormatException`.

### Use Only ICANN Rules

The list has two parts: the ICANN part with the suffixes of the registries (`com`, `co.uk`) and the private part with suffixes of companies (`github.io`, `blogspot.com`). All rule providers that read the list use both parts by default.

```cs
var ruleProvider = new SimpleHttpRuleProvider(tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("example.github.io");
//domainInfo.RegistrableDomain = "github.io";
//domainInfo.TopLevelDomain = "io";

//With TldRuleDivisionFilter.All (default)
//domainInfo.RegistrableDomain = "example.github.io";
//domainInfo.TopLevelDomain = "github.io";
```

### Configuration

The rule providers that read the list accept an `IConfiguration` with the following optional keys. A configured value has priority over the value of the constructor.

| Key                                        | Description                                                       |
| ------------------------------------------ | ----------------------------------------------------------------- |
| `Nager:PublicSuffix:DataUrl`               | Url of the list, for example a mirror in your own network         |
| `Nager:PublicSuffix:TldRuleDivisionFilter` | `All`, `ICANNOnly` or `PrivateOnly`, an invalid value throws an `InvalidOperationException` |

```json
{
  "Nager": {
    "PublicSuffix": {
      "DataUrl": "https://publicsuffix.org/list/public_suffix_list.dat",
      "TldRuleDivisionFilter": "ICANNOnly"
    }
  }
}
```

### Update the Rules

Call `BuildAsync` again to load a new version of the list. A domain parser that uses the rule provider works with the new rules immediately, a new `DomainParser` is not required.

```cs
await ruleProvider.BuildAsync(); //CachedHttpRuleProvider: downloads the list only if the cache is expired
await ruleProvider.BuildAsync(ignoreCache: true); //always downloads the list
```

### Handle a Failure on Loading the Rules

`BuildAsync` throws a `RuleLoadException` if the rules cannot be loaded (source not available, no rule or an invalid rule in the data, data that exceeds a [limit](#limits)), the cause is available via `InnerException`. Rules of a previous successful call are kept.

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

If the download fails and no rules are loaded yet (start of the application while the server is not available), the `CachedHttpRuleProvider` uses the expired list of the cache and logs a warning, `BuildAsync` does not throw in this case. With `ignoreCache: true` or with rules of a previous call the failure is always reported with a `RuleLoadException`.

The `Timeout` of the `HttpClient` (default 100 seconds) applies to the complete download and not only to the headers of the response. A download that is not completed within this time fails with a `RuleLoadException`, its `InnerException` is a `TimeoutException`.

```cs
var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
```

### Limits

The rule providers check the data against the following limits, a response that is not a public suffix list (for example of a misconfigured mirror) cannot use all the memory or fill the cache. Data that exceeds a limit fails with a `RuleLoadException`, the cache keeps its content.

| Limit                                                                     | Value                                               |
| ------------------------------------------------------------------------- | --------------------------------------------------- |
| Size of a download (`SimpleHttpRuleProvider`, `CachedHttpRuleProvider`)   | 16 MiB, the list has about 350 KB                   |
| Length of a line, a comment included                                      | 16,384 characters, the longest line has 155         |
| Length of a rule                                                          | 253 characters (the maximum length of a domain)     |

### Logging

The `SimpleHttpRuleProvider` and the `CachedHttpRuleProvider` write their messages to the `ILogger` that is passed to the constructor (the dependency injection of ASP.NET Core passes it automatically). The messages have a fixed event id, the url of the list is passed as the value `Url`. A message is only formatted if its log level is enabled.

| Event id | Name                     | Level       | Message                                                                 |
| -------- | ------------------------ | ----------- | ----------------------------------------------------------------------- |
| 1        | `UsingCache`             | Information | Use data from cache                                                     |
| 2        | `CacheUnusable`          | Warning     | The data of the cache cannot be used                                    |
| 3        | `CacheReadFailed`        | Warning     | Failure on reading the cache                                            |
| 4        | `DownloadStarted`        | Information | Start downloading data from {Url}                                       |
| 5        | `DownloadFailed`         | Error       | Failure on download from {Url}                                          |
| 6        | `ExpiredCacheUsed`       | Warning     | Failure on download from {Url}, the expired data of the cache is used   |
| 7        | `ExpiredCacheReadFailed` | Warning     | Failure on reading the expired cache                                    |
| 8        | `CacheWriteFailed`       | Warning     | The data cannot be stored in the cache                                  |

## Parse a Domain

| Method          | Result                                                                                           |
| --------------- | ------------------------------------------------------------------------------------------------ |
| `Parse`         | The `DomainInfo` or `null` if the input is not a valid domain                                     |
| `TryParse`      | `true` if the domain has a registrable domain and its top level domain is part of the list       |
| `IsValidDomain` | The same result as `TryParse` without the `DomainInfo`                                           |

```cs
if (domainParser.TryParse("sub.test.co.uk", out var domainInfo))
{
    //domainInfo.RegistrableDomain = "test.co.uk";
}

var isValid = domainParser.IsValidDomain("sub.test.co.uk");
//isValid = true;
```

An invalid input never causes an exception. `FullyQualifiedDomainName`, `TopLevelDomain` and `TopLevelDomainRule` of a `DomainInfo` always have a value. `RegistrableDomain` and `Domain` are `null` if the input is a public suffix itself, `Subdomain` is `null` if the domain has no subdomain.

### Top Level Domains That Are Not Part of the List

If no rule matches, the implicit rule `*` of the algorithm prevails and the last label is the top level domain. `IsValidDomain` and `TryParse` only accept top level domains that are part of the list.

```cs
var domainInfo = domainParser.Parse("sub.test.unlisted");
//domainInfo.RegistrableDomain = "test.unlisted";
//domainInfo.TopLevelDomain = "unlisted";
//domainInfo.TopLevelDomainRule.Name = "*";

var isValid = domainParser.IsValidDomain("sub.test.unlisted");
//isValid = false;
```

### Public Suffix as Input

A domain that is a public suffix itself has no registrable domain. `TopLevelDomain` contains the public suffix in the notation of the input, the matching rule is available via `TopLevelDomainRule`.

```cs
var domainInfo = domainParser.Parse("essex.sch.uk");
//domainInfo.FullyQualifiedDomainName = "essex.sch.uk";
//domainInfo.TopLevelDomain = "essex.sch.uk";
//domainInfo.TopLevelDomainRule.Name = "*.sch.uk";
//domainInfo.RegistrableDomain = null;
```

### Invalid Domains

`Parse` returns `null` for an input that is not a valid domain, for example an empty label (`sub..example.com`), invalid characters, more than 253 characters, an ip address or a single label that is not part of the list (`localhost`). `TryParse` and `IsValidDomain` return `false`.

The input of `Parse(string)` must be a domain. A host with port or path (`example.com:80`, `example.com/path`) or an email address (`user@example.com`) is not a domain and gives `null`.

A single trailing dot (`example.com.`) is removed. The label separators of IDNA (`。`, `．` and `｡`) are handled like a dot, `example。com` gives `example.com`. Upper case letters are converted to lower case. A domain with characters outside of ASCII must be valid for IDNA, see [Internationalized Domain Names](#internationalized-domain-names).

### Urls

Use `Parse(Uri)` for an url. `Parse(string)` also accepts a string that starts with `http://` or `https://` and uses its host. `TryParse` and `IsValidDomain` only accept a domain.

```cs
var domainInfo = domainParser.Parse(new Uri("https://sub.test.co.uk:8443/path?query=1"));
//domainInfo.FullyQualifiedDomainName = "sub.test.co.uk";
//domainInfo.RegistrableDomain = "test.co.uk";
```

### Internationalized Domain Names

A domain can be passed in unicode or in punycode notation, the result uses the notation of the input.

```cs
var domainInfo = domainParser.Parse("www.食狮.公司.cn");
//domainInfo.RegistrableDomain = "食狮.公司.cn";
//domainInfo.TopLevelDomain = "公司.cn";

domainInfo = domainParser.Parse("www.xn--85x722f.xn--55qx5d.cn");
//domainInfo.RegistrableDomain = "xn--85x722f.xn--55qx5d.cn";
//domainInfo.TopLevelDomain = "xn--55qx5d.cn";
```

#### Canonical Form

Before the rules are applied, a domain is converted to its canonical form with the [Unicode IDNA Compatibility Processing](https://www.unicode.org/reports/tr46/) (UTS #46). A browser does the same with the host of an url. Two notations that a browser resolves to the same domain give the same result, all properties of the `DomainInfo` contain the canonical form.

| Input                                        | `FullyQualifiedDomainName` | Conversion                                                    |
| -------------------------------------------- | -------------------------- | ------------------------------------------------------------- |
| `MÜNCHEN.de`                                 | `münchen.de`               | Upper case becomes lower case                                 |
| `evil.ｃｏ.uk` (fullwidth letters)            | `evil.co.uk`               | A compatibility character is replaced, the rule is `co.uk` and not `uk` |
| `exa` + soft hyphen (U+00AD) + `mple.com`    | `example.com`              | An invisible character is removed                             |
| `mu` + combining diaeresis (U+0308) + `nchen.de` | `münchen.de`           | A letter with a combining mark becomes the composed letter    |
| `XN--MNCHEN-3YA.de`                          | `xn--mnchen-3ya.de`        | Punycode stays punycode                                       |

The processing uses the settings of a browser (nontransitional processing with the checks for the text direction and for joiners). The letter `ß` is kept, `faß.de` and `fass.de` are different domains.

The rules are converted in the same way, a label in punycode is decoded. The name of a rule (`TldRule.Name`) contains its labels in Unicode, for example `公司.cn` for the rule `xn--55qx5d.cn`.

A domain that IDNA does not allow is not a domain, `Parse` returns `null` for it.

- A character that is not allowed, for example a character that is not assigned, a private use character or a control character for the text direction
- A zero width joiner or a zero width non-joiner outside of the context in which a script needs it
- A label that starts with a combining mark
- A label that mixes the text directions, for example a Hebrew and a Latin letter (bidi rule)
- A label in punycode that cannot be decoded, that encodes only ASCII or that does not contain the canonical form

In some points the library is stricter than a browser: a label consists only of letters, digits, hyphens, underscores and characters outside of ASCII, an empty label and an ip address are not valid, punycode is also checked in a domain without other characters outside of ASCII and a percent-encoded character is not decoded.

The canonical form does not detect characters that only look the same. A domain with the Cyrillic letter `а` instead of the Latin letter `a` is a valid domain of its own.

#### Unicode Version

The Unicode tables for the processing are part of the library, the current version is **Unicode 18.0.0**. The result does not depend on the operating system, on its Unicode data (ICU) or on the globalization-invariant mode of .NET. A character that is added in a later version of Unicode is not allowed until the tables are updated.

The tables are created from the Unicode Character Database with the project `Nager.PublicSuffix.UnicodeDataGenerator`. It also updates the conformance tests of the Unicode Consortium that the unit tests of the library run. Without an argument the latest version of Unicode is used.

```
dotnet run --project src/Nager.PublicSuffix.UnicodeDataGenerator
```

A new version of Unicode is published about once a year, the workflow `Update Unicode data` runs the generator once a month and creates a pull request for a new version. The Unicode data is used under the Unicode License V3, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

### Domain Normalizer

The domain normalizer checks the input and splits it into labels. The `DomainParser` uses the class `DomainNormalizer`, it converts the domain to its canonical form, see [Internationalized Domain Names](#internationalized-domain-names).

A domain is not validated with the `Uri` class of .NET. The host name rules of this class depend on the position of an underscore or a hyphen and reject some names that are valid in the DNS, for example the names of DKIM records.

```cs
var domainInfo = domainParser.Parse("mail.dkim1._domainkey.example.com");
//domainInfo.RegistrableDomain = "example.com";
//domainInfo.Subdomain = "mail.dkim1._domainkey";
```

The `Uri` class is only used to find the host of an url. An own implementation of the interface `IDomainNormalizer` can be passed as the optional second parameter of the `DomainParser`, it is used for every method of the `DomainParser`. `Parse(Uri)` passes the host of the uri to it (`Uri.Host`, a host with characters outside of ASCII as it is written in the uri).

## ASP.NET Core Integration

```cs
// after -> var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient(); //Required for CachedHttpRuleProvider
builder.Services.AddSingleton<ICacheProvider, LocalFileSystemCacheProvider>();
builder.Services.AddSingleton<IRuleProvider, CachedHttpRuleProvider>();
builder.Services.AddSingleton<IDomainParser, DomainParser>();

// after -> var app = builder.Build();

//Load the rules before the first request
var ruleProvider = app.Services.GetRequiredService<IRuleProvider>();
await ruleProvider.BuildAsync();

// minimal api
app.MapGet("/DomainInfo/{domain}", (string domain, [FromServices] IDomainParser domainParser) =>
{
    var domainInfo = domainParser.Parse(domain);
    return domainInfo is null ? Results.BadRequest() : Results.Ok(domainInfo);
})
.WithName("DomainInfo");
```

The attribute `[FromServices]` (namespace `Microsoft.AspNetCore.Mvc`) is required in a minimal api. Without it ASP.NET Core tries to bind the parameter with the method `TryParse` of the `IDomainParser` and the request fails.

The rule providers read the [configuration](#configuration) of the application, for example the `appsettings.json`.

### Update the Rules in the Background

A hosted service keeps the rules up to date while the application is running. The list is downloaded only if the cache is expired, the other calls read the cache.

```cs
// after -> var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHostedService<RuleUpdateService>();

public class RuleUpdateService(IRuleProvider ruleProvider, ILogger<RuleUpdateService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(12));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ruleProvider.BuildAsync(cancellationToken: stoppingToken);
            }
            catch (RuleLoadException exception)
            {
                logger.LogWarning(exception, "The rules cannot be updated, the previous rules are still used");
            }
        }
    }
}
```

## Performance

A domain is parsed in less than one microsecond, this includes an internationalized domain name and its conversion to the canonical form. The values are measured with [BenchmarkDotNet](https://github.com/dotnet/BenchmarkDotNet) and the complete public suffix list, the rules are loaded once and are not part of the measurement.

| Domain                          | Mean time | Allocated memory |
| ------------------------------- | --------: | ---------------: |
| `example.com`                   |    0.2 μs |            280 B |
| `www.amazon.co.uk`              |    0.2 μs |            440 B |
| `www.city.kawasaki.jp`          |    0.3 μs |            456 B |
| `www.食狮.公司.cn`              |    0.4 μs |            416 B |
| `www.xn--85x722f.xn--55qx5d.cn` |    0.6 μs |            576 B |
| `sub.test.unlisted`             |    0.2 μs |            400 B |
| `sub..example.com` (invalid)    |    0.1 μs |            192 B |

The table shows the mean time and the allocated memory of one call of `Parse`. `IsValidDomain` and `TryParse` need about the same time and the same memory.

Loading the list with 10,568 rules takes about 5 ms and allocates 2.7 MB (`LocalFileRuleProvider.BuildAsync`).

The values are measured on a virtual machine (Intel Xeon 2.10 GHz, Linux, .NET 10.0.15), the standard deviation of the measurements is up to 7 %. Run the benchmarks on your own hardware with the following command.

```
dotnet run -c Release --project src/Nager.PublicSuffix.Benchmark -- --filter "*"
```

## Migration From Version 3 to Version 4

Version 4 reports errors in a consistent way and follows the algorithm of the Public Suffix List more strictly. The following changes can affect existing code.

### Loading the Rules

| Topic                                   | Version 3                                                        | Version 4                                                   |
| --------------------------------------- | ---------------------------------------------------------------- | ----------------------------------------------------------- |
| Return type of `BuildAsync`             | `Task<bool>`                                                     | `Task`                                                      |
| Failure in `BuildAsync`                 | `false` or an exception, depending on the rule provider          | Always a `RuleLoadException`                                |
| A download larger than 16 MiB, a line longer than 16,384 characters or a rule longer than 253 characters | Loaded without a limit | `RuleLoadException`, see [Limits](#limits). `new TldRule(...)` and the methods `ParseRules` and `ParseRulesAsync` of the `TldRuleParser` throw a `FormatException` |
| Log messages of the http rule providers | Text that starts with `BuildAsync - `, event id 0                | Event id and name, the url as the value `Url`, see [Logging](#logging) |
| `Parse` before the rules are loaded     | `NullReferenceException`                                         | `InvalidOperationException`                                 |
| Invalid value for `TldRuleDivisionFilter` in the configuration | The value was ignored                     | `InvalidOperationException` in the constructor              |
| Invalid constructor argument (`null`, empty file path) | An error at a later point in time                 | `ArgumentNullException` or `ArgumentException`              |
| File of the `LocalFileRuleProvider` without a rule | No rule is loaded, every domain is invalid without a message | `RuleLoadException`                                   |
| Default directory of the `LocalFileSystemCacheProvider` | Temp directory                                   | `Nager.PublicSuffix` in the local application data of the user |

Replace the check of the return value with a `try`/`catch`, see [Handle a Failure on Loading the Rules](#handle-a-failure-on-loading-the-rules).

The cache file of version 3 in the temp directory (`publicsuffixcache.dat`) is no longer used and can be deleted. Pass the directory via `cachePath` if the cache file must stay at its location, see [Download the List With a Cache](#download-the-list-with-a-cache).

### Parsing

| Input                                                  | Version 3                                      | Version 4                                             |
| ------------------------------------------------------ | ---------------------------------------------- | ----------------------------------------------------- |
| `sub..example.com`, `exa mple.com`                     | `ParseException`                               | `null`                                                |
| `sub.test.unlisted`                                    | `null`                                         | `DomainInfo` with the rule `*`, `IsValidDomain` is `false` |
| `co.uk`, `essex.sch.uk` (public suffix)                | `FullyQualifiedDomainName` is `null`, `TopLevelDomain` is the name of the rule (`*.sch.uk`) | `FullyQualifiedDomainName` and `TopLevelDomain` are the input |
| `example.com:80`, `example.com/path`, `user@example.com` | `DomainInfo` of `example.com`                | `null`                                                |
| `mail.dkim1._domainkey.example.com` (a name that the `Uri` class rejects) | `ParseException`, a `DomainInfo` only with the `IdnMappingDomainNormalizer`. `IsValidDomain` is `false` | `DomainInfo`, `IsValidDomain` is `true` |
| `example.com..`                                        | `DomainInfo` of `example.com`                  | `null`                                                |
| A domain with more than 253 characters                 | `DomainInfo`                                   | `null`                                                |
| `example。com`                                         | `DomainInfo` without values                    | `DomainInfo` of `example.com`                         |
| `evil.ｃｏ.uk` (fullwidth letters)                      | Input unchanged, the rule is `co.uk` or `uk` depending on the domain normalizer and the operating system | `DomainInfo` of `evil.co.uk` with the rule `co.uk` |
| A domain with a soft hyphen or another invisible character | Input unchanged                            | The character is removed                              |
| A domain that IDNA does not allow, for example a label with a Hebrew and a Latin letter | `DomainInfo`  | `null`                                                |
| `xn--zz.com` (invalid punycode)                        | `DomainInfo` or `ArgumentException`, depending on the domain normalizer | `null`                       |

- `Parse` no longer throws a `ParseException`, check the result for `null`. The exception class has been removed, remove a `catch (ParseException)`.
- Use `TryParse` or `IsValidDomain` if a top level domain that is not part of the list must be rejected.
- A domain is no longer validated with the `Uri` class of .NET. The host name rules of this class reject some names that are valid in the DNS, see [Domain Normalizer](#domain-normalizer). The class also rejected a label with more than 63 characters in some positions. The length of a label is not checked, only the length of the domain is limited (253 characters).
- `Parse(string)` uses the host of an input that starts with `http://` or `https://`. In version 3 this depended on the domain normalizer, the `IdnMappingDomainNormalizer` returned `null` or the input unchanged.
- `Parse(Uri)` passes the host of the uri to an own `IDomainNormalizer`, the domain normalizer decides about it like about the input of `Parse(string)`. In version 3 `Parse(Uri)` ignored the domain normalizer.
- An internationalized domain name is converted to its canonical form with Unicode tables that are part of the library, see [Internationalized Domain Names](#internationalized-domain-names). The class `IdnMapping` of .NET and the Unicode data of the operating system are no longer used, the result is the same on every system. Compare a stored domain with the canonical form of version 4.
- A rule is converted to the canonical form too. An own rule in punycode (`xn--55qx5d.cn`) or in another notation of Unicode never matched in version 3, now it matches like the rule in its canonical form. `TldRule.Name` contains the labels in Unicode (`公司.cn`), a rule that IDNA does not allow is rejected with a `FormatException`. The rules of the Public Suffix List are already in their canonical form and do not change.
- The host of an url with a control character for the text direction is not valid. The `Uri` class removes such a character, version 3 returned the host without it.

### API

- The classes `UriDomainNormalizer` and `IdnMappingDomainNormalizer` were removed. The class `DomainNormalizer` replaces both and is the default of the `DomainParser`, remove the second argument of the constructor (`new DomainParser(ruleProvider)`). The method of the interface `IDomainNormalizer` is now `bool TryNormalize(string domain, out string? normalizedDomain, out List<string>? labels)` instead of `PartlyNormalizeDomainAndExtractFullyNormalizedParts`. An own implementation returns `false` for an invalid domain instead of `null`.
- `DomainInfo` has only the constructor `DomainInfo(string, TldRule)`, it throws an exception for invalid arguments. The properties `FullyQualifiedDomainName`, `TopLevelDomain` and `TopLevelDomainRule` are no longer nullable.
- `IDomainParser.TryParse` is also part of the interface for .NET Standard 2.0. Own implementations of the interface need this method.
- `LoadFromUrlAsync` of the `SimpleHttpRuleProvider` and the `CachedHttpRuleProvider` was removed.
- The protected field `_domainDataStructure` of the `BaseRuleProvider` was removed. Own rule providers use `SetDomainDataStructure` or `CreateDomainDataStructure`.
- The classes of the library are sealed: `DomainParser`, `DomainInfo`, `DomainNormalizer`, `TldRule`, `TldRuleParser`, `DomainDataStructure`, `RuleLoadException`, the rule providers and the `LocalFileSystemCacheProvider`. An own rule provider derives from `BaseRuleProvider` or implements `IRuleProvider`, the other extension points are the interfaces `IDomainParser`, `IDomainNormalizer`, `ICacheProvider` and `IStreamingCacheProvider`. The `SimpleHttpRuleProvider` no longer has the method `Dispose(bool)`.
- Every method of `ICacheProvider` and `IStreamingCacheProvider` has a `CancellationToken`, the `CachedHttpRuleProvider` passes the token of `BuildAsync`. `bool IsCacheValid()` is replaced by `Task<bool> IsCacheValidAsync(CancellationToken cancellationToken = default)`, the other methods are `GetAsync(CancellationToken)`, `SetAsync(string, CancellationToken)` and `GetReaderAsync(CancellationToken)`. An own cache provider implements the new signatures; a canceled operation throws an `OperationCanceledException`, which the rule provider does not treat as an unusable cache.
- `TldRule` rejects a rule with whitespace or other invalid characters with a `FormatException`, also an exception rule with only one label (`!com`) or with a wildcard (`!*.foo`). `Equals` compares the name and the type of the rule.
- `TldRule.ToString()` of an exception rule returns the rule as it is written in the list (`!www.ck`), `new TldRule(rule.ToString())` creates the same rule. `Name` is unchanged (`www.ck`). The properties of `TldRule` have no setter.
- The `DomainParser` no longer changes the list of labels that an own `IDomainNormalizer` returns, the domain normalizer can return the same list for several calls.
