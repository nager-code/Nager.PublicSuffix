# Nager.PublicSuffix (PSL)

With so many different endings for domain names, it's hard to know if they're valid or not.
This project uses a list from **publicsuffix.org**, which keeps track of all the common endings like `.com` or `.org`.
It checks domain names against this list to see if they're okay.
Then, it splits the domain into three parts: the ending (like .com), the main part (like google), and any subparts (like www).
You can find the list on GitHub under [publicsuffix list repository](https://github.com/publicsuffix/list).

## Use Cases

- Cookie restriction for browsers
- Domain highlighting in the URL bar of browsers
- DMARC E-Mail Security
- Certificate requests (ACME)
- Determining Valid Wildcard Certificates
- Two-factor authentication (FIDO)

## Code Examples

### Analyze a Domain Using the Online Public Suffix List

Use a remote source to always work with the latest public suffix list.

```cs
using var ruleProvider = new SimpleHttpRuleProvider();
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("sub.test.co.uk");
//domainInfo.Domain = "test";
//domainInfo.FullyQualifiedDomainName = "sub.test.co.uk";
//domainInfo.RegistrableDomain = "test.co.uk";
//domainInfo.Subdomain = "sub";
//domainInfo.TopLevelDomain = "co.uk";
```

### Analyze a Domain Using the Online Public Suffix List With a Cache

The list is downloaded only if the cache is empty or expired.
The `LocalFileSystemCacheProvider` stores the list in a file in the local application data of the user (directory `Nager.PublicSuffix`), it expires after one day.
The directory can be changed via `cachePath`, it should only be writable for the user of the application.

```cs
var httpClient = new HttpClient();
var cacheProvider = new LocalFileSystemCacheProvider();
var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("sub.test.co.uk");
```

### Analyze a Domain Using a Local Public Suffix List

Use a local public suffix list file to analyze domains.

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

### Check Whether a Domain Is Valid

`TryParse` and `IsValidDomain` accept a domain that has a registrable domain and a top level domain that is part of the list.

```cs
if (domainParser.TryParse("sub.test.co.uk", out var domainInfo))
{
    //domainInfo.RegistrableDomain = "test.co.uk";
}

var isValid = domainParser.IsValidDomain("sub.test.co.uk");
//isValid = true;
```

### Top Level Domains That Are Not Part of the List

`Parse` follows the algorithm of the Public Suffix List and passes the official [test vectors](https://github.com/publicsuffix/list/blob/main/tests/test_psl.txt).
If no rule matches, the implicit rule `*` prevails and the last label is the top level domain.
`IsValidDomain` and `TryParse` only accept top level domains that are part of the list.

```cs
var domainInfo = domainParser.Parse("sub.test.unlisted");
//domainInfo.RegistrableDomain = "test.unlisted";
//domainInfo.TopLevelDomain = "unlisted";
//domainInfo.TopLevelDomainRule.Name = "*";

var isValid = domainParser.IsValidDomain("sub.test.unlisted");
//isValid = false;
```

### Public Suffix as Input

A domain that is a public suffix itself has no registrable domain.
`TopLevelDomain` contains the public suffix in the notation of the input, the matching rule is available via `TopLevelDomainRule`.

```cs
var domainInfo = domainParser.Parse("essex.sch.uk");
//domainInfo.FullyQualifiedDomainName = "essex.sch.uk";
//domainInfo.TopLevelDomain = "essex.sch.uk";
//domainInfo.TopLevelDomainRule.Name = "*.sch.uk";
//domainInfo.RegistrableDomain = null;
```

### Invalid Domains

`Parse` returns `null` for an input that is not a valid domain, for example an empty label (`sub..example.com`), invalid characters, more than 253 characters, an ip address or a single label that is not part of the list (`localhost`).
It does not throw an exception for such an input, `TryParse` and `IsValidDomain` return `false`.

The input of `Parse(string)` must be a domain.
A host with port or path (`example.com:80`, `example.com/path`) or an email address (`user@example.com`) is not a domain and gives `null`.
For an url use `Parse(Uri)`, `Parse(string)` also accepts a string that starts with `http://` or `https://` and uses its host.

A single trailing dot (`example.com.`) is removed.
The label separators of IDNA (`。`, `．` and `｡`) are handled like a dot, `example。com` gives `example.com`.

The length of a label is not checked by default.
With `new DomainParser(ruleProvider, new DomainNormalizer(checkDnsLengthLimits: true))` a domain must fit into the DNS: every label has at most 63 characters and the domain at most 253 characters, both counted in punycode (`xn--...`).

### Internationalized Domain Names

A domain can be passed in unicode or in punycode notation, the result uses the notation of the input.
Before the rules are applied, the domain is converted to its canonical form with the [Unicode IDNA Compatibility Processing](https://www.unicode.org/reports/tr46/) (UTS #46), as a browser does it.
Upper case becomes lower case, a compatibility character like a fullwidth letter is replaced and an invisible character like a soft hyphen is removed.
`evil.ｃｏ.uk` with fullwidth letters gives `evil.co.uk` with the rule `co.uk`.

A domain that IDNA does not allow gives `null`, for example a character that is not allowed, a label that mixes the text directions or invalid punycode.

The Unicode tables are part of the library (Unicode 18.0.0), the result does not depend on the operating system or its Unicode data (ICU).

### Use Only ICANN Rules

The list has an ICANN part (`com`, `co.uk`) and a private part with suffixes of companies (`github.io`), both parts are used by default.

```cs
var ruleProvider = new SimpleHttpRuleProvider(tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
await ruleProvider.BuildAsync();

var domainParser = new DomainParser(ruleProvider);

var domainInfo = domainParser.Parse("example.github.io");
//domainInfo.RegistrableDomain = "github.io";
//domainInfo.TopLevelDomain = "io";
```

### Handle a Failure on Loading the Rules

`BuildAsync` throws a `RuleLoadException` if the rules cannot be loaded (source not available, no rule or an invalid rule in the data), the cause is available via `InnerException`.
Rules of a previous successful call are kept.
`Parse` throws an `InvalidOperationException` if no rules are loaded.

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

If the download fails and no rules are loaded yet, the `CachedHttpRuleProvider` uses the expired list of the cache and logs a warning.
The `Timeout` of the `HttpClient` applies to the complete download.

## More Information

The [documentation on GitHub](https://github.com/nager/Nager.PublicSuffix#readme) describes the configuration, the domain normalizer, the integration in ASP.NET Core and the migration from version 3 to version 4.
