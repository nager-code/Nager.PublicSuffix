using Nager.PublicSuffix.UnicodeDataGenerator;
using System.Text.RegularExpressions;

// Creates the Unicode tables of the library and the test data of the unit tests from the files of the Unicode Character Database.
// The Unicode version in the README files is updated too.
//
// Usage: dotnet run --project src/Nager.PublicSuffix.UnicodeDataGenerator [-- [version] [--data-directory <directory>]]
//
//   version            The Unicode version, for example 18.0.0. The default is the latest version.
//   --data-directory   A directory with the files of the Unicode Character Database, a file that is missing is downloaded into it.
//                      Without this option the files are downloaded into a new temporary directory that only the user can access,
//                      it is deleted at the end.

const string PublicUrl = "https://www.unicode.org/Public";

string? version = null;
string? dataDirectory = null;

for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--data-directory" && i + 1 < args.Length)
    {
        dataDirectory = args[++i];
        continue;
    }

    if (Regex.IsMatch(args[i], @"^\d+\.\d+\.\d+$"))
    {
        version = args[i];
        continue;
    }

    Console.Error.WriteLine($"Unknown argument {args[i]}");
    return 1;
}

var repositoryDirectory = FindRepositoryDirectory();
using var httpClient = new HttpClient();

if (version == null)
{
    var readMe = await httpClient.GetStringAsync($"{PublicUrl}/UCD/latest/ucd/ReadMe.txt");
    var match = Regex.Match(readMe, @"version (\d+\.\d+\.\d+)");
    if (!match.Success)
    {
        Console.Error.WriteLine("The latest Unicode version cannot be determined");
        return 1;
    }

    version = match.Groups[1].Value;
}

Console.WriteLine($"Unicode version {version}");

// A fixed directory in the temp directory can be created by another user of the computer before, its files would become part of the tables.
// The new directory has a random name and only the user can access it on Linux and macOS.
var temporaryDataDirectory = dataDirectory == null ? Directory.CreateTempSubdirectory($"unicode-{version}-") : null;
dataDirectory ??= temporaryDataDirectory!.FullName;
Directory.CreateDirectory(dataDirectory);

try
{
    return await GenerateAsync(httpClient, repositoryDirectory, dataDirectory, version);
}
finally
{
    temporaryDataDirectory?.Delete(recursive: true);
}

static async Task<int> GenerateAsync(HttpClient httpClient, string repositoryDirectory, string dataDirectory, string version)
{
    var files = new Dictionary<string, string>
    {
        ["IdnaMappingTable.txt"] = "idna/IdnaMappingTable.txt",
        ["IdnaTestV2.txt"] = "idna/IdnaTestV2.txt",
        ["UnicodeData.txt"] = "ucd/UnicodeData.txt",
        ["DerivedNormalizationProps.txt"] = "ucd/DerivedNormalizationProps.txt",
        ["NormalizationTest.txt"] = "ucd/NormalizationTest.txt",
        ["DerivedBidiClass.txt"] = "ucd/extracted/DerivedBidiClass.txt",
        ["DerivedJoiningType.txt"] = "ucd/extracted/DerivedJoiningType.txt",
    };

    foreach (var file in files)
    {
        var filePath = Path.Combine(dataDirectory, file.Key);
        if (!File.Exists(filePath))
        {
            var url = $"{PublicUrl}/{version}/{file.Value}";
            Console.WriteLine($"Download {url}");
            await File.WriteAllBytesAsync(filePath, await httpClient.GetByteArrayAsync(url));
        }

        // A file of another version must not be mixed into the tables
        var head = string.Join('\n', File.ReadLines(filePath).Take(12));
        if (file.Key != "UnicodeData.txt" && !head.Contains(version))
        {
            Console.Error.WriteLine($"{filePath} does not belong to Unicode {version}");
            return 1;
        }
    }

    var unicodeData = UnicodeFiles.Read(dataDirectory);

    var libraryDirectory = Path.Combine(repositoryDirectory, "src", "Nager.PublicSuffix", "Unicode");
    var testDataDirectory = Path.Combine(repositoryDirectory, "src", "Nager.PublicSuffix.UnitTest", "UnicodeData");
    Directory.CreateDirectory(libraryDirectory);
    Directory.CreateDirectory(testDataDirectory);

    Write(Path.Combine(libraryDirectory, "IdnaData.cs"), TableWriter.CreateIdnaData(unicodeData, version));
    Write(Path.Combine(libraryDirectory, "NormalizationData.cs"), TableWriter.CreateNormalizationData(unicodeData, version));

    foreach (var testFile in new[] { "IdnaTestV2.txt", "NormalizationTest.txt" })
    {
        File.Copy(Path.Combine(dataDirectory, testFile), Path.Combine(testDataDirectory, testFile), overwrite: true);
        Console.WriteLine($"Copied {testFile}");
    }

    // The documentation names the version of the tables
    foreach (var readMePath in new[] { Path.Combine(repositoryDirectory, "README.md"), Path.Combine(repositoryDirectory, "src", "Nager.PublicSuffix", "README.md") })
    {
        var text = File.ReadAllText(readMePath);
        var updatedText = Regex.Replace(text, @"Unicode \d+\.\d+\.\d+", $"Unicode {version}");
        if (updatedText != text)
        {
            File.WriteAllText(readMePath, updatedText);
            Console.WriteLine($"Updated {readMePath}");
        }
    }

    return 0;
}

static void Write(string filePath, string content)
{
    // Same encoding as the other source files of the library, the line endings are those of the generator's platform independent of this
    File.WriteAllText(filePath, content.ReplaceLineEndings("\n"), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    Console.WriteLine($"Created {filePath} ({new FileInfo(filePath).Length / 1024} KB)");
}

static string FindRepositoryDirectory()
{
    var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (directory != null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "src", "Nager.PublicSuffix", "Nager.PublicSuffix.csproj")))
        {
            return directory.FullName;
        }

        directory = directory.Parent;
    }

    throw new InvalidOperationException("Start the generator inside of the repository");
}
