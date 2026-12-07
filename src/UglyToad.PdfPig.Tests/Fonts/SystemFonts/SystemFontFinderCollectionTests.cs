namespace UglyToad.PdfPig.Tests.Fonts.SystemFonts
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Threading;
    using System.Threading.Tasks;
    using PdfPig.Fonts.SystemFonts;
    using PdfPig.Fonts.TrueType;
    using PdfPig.Fonts.TrueType.Parser;
    using UglyToad.PdfPig.Tests.Fonts.TrueType.Parser;

    public class SystemFontFinderCollectionTests
    {
        [SkippableFact]
        public void FindsEveryFaceOfAnInstalledCollection()
        {
            var path = TrueTypeCollectionParserTests.WindowsCollection;
            Skip.IfNot(File.Exists(path), $"Skipped because {path} is not installed.");

            // Every face, so the later ones are found through the names mapped when the file was first read.
            foreach (var face in TrueTypeFontParser.ParseCollection(new TrueTypeDataBytes(File.ReadAllBytes(path))))
            {
                var name = face.TableRegister.NameTable!.GetPostscriptName()!;

                var found = SystemFontFinder.Instance.GetTrueTypeFont(name);

                Assert.NotNull(found);
                Assert.Equal(name, found.TableRegister.NameTable!.GetPostscriptName());
            }
        }

        [SkippableFact]
        public async Task FindsFacesOfACollectionThatTwoSearchesReadAtTheSameTime()
        {
            var path = TrueTypeCollectionParserTests.WindowsCollection;
            Skip.IfNot(File.Exists(path), $"Skipped because {path} is not installed.");

            var names = TrueTypeFontParser.ParseCollection(new TrueTypeDataBytes(File.ReadAllBytes(path)))
                .Select(face => face.TableRegister.NameTable!.GetPostscriptName()!)
                .ToArray();

            var cache = (ConcurrentDictionary<string, TrueTypeFont>)typeof(SystemFontFinder)
                .GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)!
                .GetValue(null)!;

            var pair = names.Take(2).ToArray();

            // A new finder and no cached fonts for each attempt, so that both searches read the files.
            for (var attempt = 0; attempt < 30; attempt++)
            {
                cache.Clear();
                var finder = (SystemFontFinder)Activator.CreateInstance(typeof(SystemFontFinder), true)!;

                using var barrier = new Barrier(pair.Length);
                var searches = pair.Select(name => Task.Factory.StartNew(() =>
                {
                    barrier.SignalAndWait();
                    return finder.GetTrueTypeFont(name);
                }, TaskCreationOptions.LongRunning)).ToArray();

                var results = await Task.WhenAll(searches);

                for (var i = 0; i < pair.Length; i++)
                {
                    var found = results[i];

                    Assert.NotNull(found);
                    Assert.Equal(pair[i], found.TableRegister.NameTable!.GetPostscriptName());
                }
            }
        }
    }
}
