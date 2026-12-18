using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FujiyNotepad.Core;
using FujiyNotepad.TestSupport;

namespace FujiyNotepad.Core.Tests
{
    public class TextSearcherTests
    {
        private sealed class SyncProgress : IProgress<int>
        {
            public readonly List<int> Values = new();

            // Synchronous so tests observe every report deterministically (unlike Progress<T>, which posts).
            public void Report(int value) => Values.Add(value);
        }

        private static async Task<List<long>> SearchAll(IByteSource source, string pattern, int chunkSize = 1 << 20)
        {
            var searcher = new TextSearcher(source, chunkSize);
            var results = new List<long>();
            await foreach (long offset in searcher.Search(0, System.Text.Encoding.ASCII.GetBytes(pattern)))
            {
                results.Add(offset);
            }
            return results;
        }

        [Fact]
        public async Task Search_FindsAllOccurrences()
        {
            var source = new InMemoryByteSource("abcabcabc");
            Assert.Equal(new long[] { 0, 3, 6 }, await SearchAll(source, "abc"));
        }

        [Fact]
        public async Task Search_FindsNewlines()
        {
            var source = new InMemoryByteSource("a\nbb\nccc\n");
            Assert.Equal(new long[] { 1, 4, 8 }, await SearchAll(source, "\n"));
        }

        [Fact]
        public async Task Search_MatchAcrossChunkBoundary_IsFound()
        {
            // Pattern straddles the boundary when chunkSize splits "needle" in half.
            var source = new InMemoryByteSource("xxxxneedleyyyy");
            Assert.Equal(new long[] { 4 }, await SearchAll(source, "needle", chunkSize: 6));
        }

        [Fact]
        public async Task Search_MultipleChunks_FindsAcrossWholeStream()
        {
            var source = new InMemoryByteSource("a.b.c.d.e.f.g.h");
            Assert.Equal(new long[] { 1, 3, 5, 7, 9, 11, 13 }, await SearchAll(source, ".", chunkSize: 4));
        }

        [Fact]
        public async Task Search_StartOffsetBeyondEnd_YieldsNothing()
        {
            var source = new InMemoryByteSource("abc");
            var searcher = new TextSearcher(source);
            var results = new List<long>();
            await foreach (long offset in searcher.Search(100, Ascii("a"), token: TestContext.Current.CancellationToken))
            {
                results.Add(offset);
            }
            Assert.Empty(results);
        }

        [Fact]
        public void SearchBackward_YieldsDescendingThenMinusOneForNewline()
        {
            var source = new InMemoryByteSource("a\nb\nc");
            var searcher = new TextSearcher(source);
            Assert.Equal(new long[] { 3, 1, -1 }, new List<long>(searcher.SearchBackward(5, (byte)'\n')));
        }

        [Fact]
        public void SearchBackward_NonNewline_NoMinusOneSentinel()
        {
            var source = new InMemoryByteSource("axbxc");
            var searcher = new TextSearcher(source);
            Assert.Equal(new long[] { 3, 1 }, new List<long>(searcher.SearchBackward(5, (byte)'x')));
        }

        [Fact]
        public async Task Search_ReportsProgress_FromZeroToHundredMonotonically()
        {
            // No match, so the search scans the whole source and reports progress to completion.
            var source = new InMemoryByteSource(new string('.', 100));
            var searcher = new TextSearcher(source, chunkSize: 10);
            var progress = new SyncProgress();

            await foreach (long _ in searcher.Search(0, Ascii("zzz"), progress, TestContext.Current.CancellationToken))
            {
            }

            Assert.Equal(0, progress.Values.First());
            Assert.Equal(100, progress.Values.Last());
            Assert.Equal(progress.Values.OrderBy(v => v), progress.Values); // non-decreasing
        }

        [Fact]
        public async Task Search_PreCancelledToken_YieldsNothing()
        {
            var source = new InMemoryByteSource("abcabcabc");
            var searcher = new TextSearcher(source);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var results = new List<long>();
            await foreach (long m in searcher.Search(0, System.Text.Encoding.ASCII.GetBytes("abc"), token: cts.Token))
            {
                results.Add(m);
            }

            Assert.Empty(results);
        }

        [Fact]
        public async Task Search_CancelDuringEnumeration_StopsEarlyWithoutThrowing()
        {
            // "abab..." has 1000 matches; cancelling after the first stops between chunks (cooperatively).
            var source = new InMemoryByteSource(string.Concat(Enumerable.Repeat("ab", 1000)));
            var searcher = new TextSearcher(source, chunkSize: 8);
            using var cts = new CancellationTokenSource();

            var results = new List<long>();
            await foreach (long m in searcher.Search(0, System.Text.Encoding.ASCII.GetBytes("ab"), token: cts.Token))
            {
                results.Add(m);
                cts.Cancel();
            }

            Assert.NotEmpty(results);
            Assert.True(results.Count < 1000, $"expected an early stop, got {results.Count} matches");
        }

        private static async Task<List<long>> SearchAll(IByteSource source, string pattern, SearchOptions options, int chunkSize = 1 << 20)
        {
            var searcher = new TextSearcher(source, chunkSize);
            var results = new List<long>();
            await foreach (long offset in searcher.Search(0, System.Text.Encoding.ASCII.GetBytes(pattern), options))
            {
                results.Add(offset);
            }
            return results;
        }

        [Fact]
        public async Task Search_CaseSensitiveByDefault_SkipsDifferentCase()
        {
            var source = new InMemoryByteSource("ABCabc");
            Assert.Equal(new long[] { 3 }, await SearchAll(source, "abc"));
        }

        [Fact]
        public async Task Search_IgnoreCase_MatchesEitherCase()
        {
            var source = new InMemoryByteSource("ABCabcAbC");
            Assert.Equal(new long[] { 0, 3, 6 }, await SearchAll(source, "abc", new SearchOptions { IgnoreCase = true }));
        }

        [Fact]
        public async Task Search_IgnoreCase_AcrossChunkBoundary_IsFound()
        {
            var source = new InMemoryByteSource("xxxxNeEdLeyyyy");
            Assert.Equal(new long[] { 4 }, await SearchAll(source, "needle", new SearchOptions { IgnoreCase = true }, chunkSize: 6));
        }

        [Fact]
        public async Task Search_WholeWord_ExcludesMatchesInsideWords()
        {
            // "cat" stands alone at 0 and 12; the ones inside "catalog" (4) and "scatter" (17) are excluded.
            var source = new InMemoryByteSource("cat catalog cat scatter");
            Assert.Equal(new long[] { 0, 12 }, await SearchAll(source, "cat", new SearchOptions { WholeWord = true }));
        }

        [Fact]
        public async Task Search_WholeWord_TreatsDigitsAndUnderscoreAsWordChars()
        {
            // Only the trailing standalone "cat" qualifies; '_' and digits are word characters.
            var source = new InMemoryByteSource("cat_cat cat1 cat");
            Assert.Equal(new long[] { 13 }, await SearchAll(source, "cat", new SearchOptions { WholeWord = true }));
        }

        [Fact]
        public async Task Search_WholeWord_AcrossChunkBoundary_ChecksNeighbourBytes()
        {
            // The match at 4 straddles the chunk split; its right neighbour ('s') must still exclude it,
            // while the standalone match at 11 qualifies.
            var source = new InMemoryByteSource("xxx cats cat");
            Assert.Equal(new long[] { 9 }, await SearchAll(source, "cat", new SearchOptions { WholeWord = true }, chunkSize: 6));
        }

        [Fact]
        public async Task Search_IgnoreCaseAndWholeWord_Combined()
        {
            var source = new InMemoryByteSource("Cat CAT cats");
            Assert.Equal(new long[] { 0, 4 }, await SearchAll(source, "cat", new SearchOptions { IgnoreCase = true, WholeWord = true }));
        }

        [Fact]
        public async Task Search_SelfOverlappingPattern_YieldsNonOverlappingMatches()
        {
            // "xxx" in "xxxxxx" must match at 0 and 3 (not 0/1/2/3), like a text editor's find.
            var source = new InMemoryByteSource("xxxxxx");
            Assert.Equal(new long[] { 0, 3 }, await SearchAll(source, "xxx"));
        }

        [Fact]
        public async Task Search_SelfOverlappingPattern_NonOverlapping_AcrossChunkBoundary()
        {
            // chunkSize 5 splits the run of 9; the cross-chunk carry must not re-yield an overlapping match.
            var source = new InMemoryByteSource("xxxxxxxxx");
            Assert.Equal(new long[] { 0, 3, 6 }, await SearchAll(source, "xxx", chunkSize: 5));
        }

        private static long? FindLast(IByteSource source, string pattern, long beforeOffset, SearchOptions options = default, int chunkSize = 1 << 20)
        {
            var searcher = new TextSearcher(source, chunkSize);
            return searcher.FindLastBefore(beforeOffset, System.Text.Encoding.ASCII.GetBytes(pattern), options);
        }

        [Fact]
        public void FindLastBefore_ReturnsHighestMatchStrictlyBeforeOffset()
        {
            // "ab" occurs at 0, 4, 8; the last start before offset 8 is 4 (8 itself is not "before").
            var source = new InMemoryByteSource("ab..ab..ab");
            Assert.Equal(4, FindLast(source, "ab", beforeOffset: 8));
        }

        [Fact]
        public void FindLastBefore_OffsetPastEnd_ReturnsLastMatch()
        {
            // A large beforeOffset (e.g. wrap-around) yields the final occurrence in the file.
            var source = new InMemoryByteSource("ab..ab..ab");
            Assert.Equal(8, FindLast(source, "ab", beforeOffset: long.MaxValue));
        }

        [Fact]
        public void FindLastBefore_NoMatchBeforeOffset_ReturnsNull()
        {
            var source = new InMemoryByteSource("....ab..ab");
            Assert.Null(FindLast(source, "ab", beforeOffset: 4));
        }

        [Fact]
        public void FindLastBefore_PatternLongerThanFile_ReturnsNull()
        {
            var source = new InMemoryByteSource("ab");
            Assert.Null(FindLast(source, "abc", beforeOffset: long.MaxValue));
        }

        [Fact]
        public void FindLastBefore_MatchStraddlingChunkBoundary_IsFound()
        {
            // chunkSize 6 splits "needle"; the backward block scan's overlap must still complete the match.
            var source = new InMemoryByteSource("xxxxneedleyyyy");
            Assert.Equal(4, FindLast(source, "needle", beforeOffset: long.MaxValue, chunkSize: 6));
        }

        [Fact]
        public void FindLastBefore_LastMatchSpansMultipleChunks_ScansBackwardUntilFound()
        {
            // Only one match, in the first chunk; the scan must walk back through several empty chunks.
            var source = new InMemoryByteSource("needle" + new string('.', 30));
            Assert.Equal(0, FindLast(source, "needle", beforeOffset: long.MaxValue, chunkSize: 4));
        }

        [Fact]
        public void FindLastBefore_IgnoreCase_MatchesEitherCase()
        {
            var source = new InMemoryByteSource("abcABCabc");
            Assert.Equal(6, FindLast(source, "ABC", beforeOffset: long.MaxValue, options: new SearchOptions { IgnoreCase = true }));
        }

        [Fact]
        public void FindLastBefore_WholeWord_SkipsMatchesInsideWords()
        {
            // Standalone "cat" at 0 and 12; the ones inside "catalog" (4) and "scatter" (17) are excluded.
            var source = new InMemoryByteSource("cat catalog cat scatter");
            Assert.Equal(12, FindLast(source, "cat", beforeOffset: long.MaxValue, options: new SearchOptions { WholeWord = true }));
        }

        [Fact]
        public void FindLastBefore_WholeWord_AcrossChunkBoundary_ChecksNeighbourBytes()
        {
            // "cat" at 4 (in "cats") straddles the chunk split and must be excluded; the standalone "cat" at 9 wins.
            var source = new InMemoryByteSource("xxx cats cat");
            Assert.Equal(9, FindLast(source, "cat", beforeOffset: long.MaxValue, options: new SearchOptions { WholeWord = true }, chunkSize: 6));
        }

        [Fact]
        public void FindLastBefore_SelfOverlapping_ReturnsNearestNonOverlappingBeforeOffset()
        {
            // "xxx" in "xxxxxx": from end (offset 6) the previous match is 3; the canonical forward set is {0,3}.
            var source = new InMemoryByteSource("xxxxxx");
            Assert.Equal(3, FindLast(source, "xxx", beforeOffset: 6));
        }

        [Fact]
        public async Task Search_UnitAlignment_KeepsOnlyAlignedMatches()
        {
            // 'x' sits at offsets 0, 2, 4 (all multiples of 2) in "xAxAxA"; alignment 2 keeps them all.
            Assert.Equal(new long[] { 0, 2, 4 }, await SearchAll(new InMemoryByteSource("xAxAxA"), "x", new SearchOptions { UnitAlignment = 2 }));
        }

        [Fact]
        public async Task Search_UnitAlignment_SkipsMisalignedMatches()
        {
            // 'x' sits at offsets 1, 3, 5 (all odd) in "AxAxAx"; alignment 2 rejects every one.
            Assert.Empty(await SearchAll(new InMemoryByteSource("AxAxAx"), "x", new SearchOptions { UnitAlignment = 2 }));
        }

        [Fact]
        public void FindLastBefore_UnitAlignment_ReturnsHighestAlignedMatch()
        {
            // 'x' at 0, 2, 5; alignment 2 rejects the odd match at 5, so the previous aligned match is 2.
            var searcher = new TextSearcher(new InMemoryByteSource("xAxAAx"));
            Assert.Equal(2, searcher.FindLastBefore(long.MaxValue, Ascii("x"),
                new SearchOptions { UnitAlignment = 2 }, TestContext.Current.CancellationToken));
        }

        // ----- Whole-word find in multi-byte encodings (issue #38) -----
        //
        // In UTF-16/UTF-32 the byte immediately next to a match is the high/low byte of an adjacent code unit
        // (zero for an ASCII neighbour), not the neighbour character. A byte-level boundary check would mistake
        // that zero byte for a word boundary and wrongly accept a match inside a word; the code-unit-aware check
        // reconstructs the whole neighbour unit (honouring endianness) and classifies the real character.

        private static async Task<List<long>> SearchAll(IByteSource source, byte[] pattern, SearchOptions options, int chunkSize = 1 << 20)
        {
            var searcher = new TextSearcher(source, chunkSize);
            var results = new List<long>();
            await foreach (long offset in searcher.Search(0, pattern, options))
            {
                results.Add(offset);
            }
            return results;
        }

        [Fact]
        public async Task Search_WholeWord_Utf16Le_ExcludesEmbeddedViaCodeUnitNeighbour()
        {
            // "scat cat": the inner "cat" is preceded by 's'. In UTF-16LE the byte before it is the zero high
            // byte of 's', so only a code-unit-aware check rejects it; the standalone "cat" (at char 5) wins.
            var enc = System.Text.Encoding.Unicode; // UTF-16 LE
            var source = new InMemoryByteSource(enc.GetBytes("scat cat"));
            var options = new SearchOptions { WholeWord = true, UnitAlignment = 2 };
            Assert.Equal(new long[] { 5 * 2 }, await SearchAll(source, enc.GetBytes("cat"), options));
        }

        [Fact]
        public async Task Search_WholeWord_Utf16Be_ExcludesEmbeddedViaCodeUnitNeighbour()
        {
            // "cats cat": the inner "cat" is followed by 's'. In UTF-16BE the byte after it is the zero high
            // byte of 's', so the byte-level check used to accept it; the standalone "cat" (at char 5) wins.
            var enc = System.Text.Encoding.BigEndianUnicode; // UTF-16 BE
            var source = new InMemoryByteSource(enc.GetBytes("cats cat"));
            var options = new SearchOptions { WholeWord = true, UnitAlignment = 2, BigEndian = true };
            Assert.Equal(new long[] { 5 * 2 }, await SearchAll(source, enc.GetBytes("cat"), options));
        }

        [Fact]
        public async Task Search_WholeWord_Utf32Le_ExcludesEmbeddedViaCodeUnitNeighbour()
        {
            var enc = new System.Text.UTF32Encoding(false, false); // UTF-32 LE
            var source = new InMemoryByteSource(enc.GetBytes("scat cat"));
            var options = new SearchOptions { WholeWord = true, UnitAlignment = 4 };
            Assert.Equal(new long[] { 5 * 4 }, await SearchAll(source, enc.GetBytes("cat"), options));
        }

        [Fact]
        public async Task Search_WholeWord_Utf32Be_ExcludesEmbeddedViaCodeUnitNeighbour()
        {
            var enc = new System.Text.UTF32Encoding(true, false); // UTF-32 BE
            var source = new InMemoryByteSource(enc.GetBytes("cats cat"));
            var options = new SearchOptions { WholeWord = true, UnitAlignment = 4, BigEndian = true };
            Assert.Equal(new long[] { 5 * 4 }, await SearchAll(source, enc.GetBytes("cat"), options));
        }

        [Fact]
        public async Task Search_WholeWord_Utf16Le_FindsStandaloneAndExcludesWordCharNeighbours()
        {
            // "cat cat_ 1cat cat": standalone at char 0 and 14; "cat_" (underscore after) and "1cat" (digit
            // before) are embedded and excluded — both word-char neighbours seen at the code-unit level.
            var enc = System.Text.Encoding.Unicode; // UTF-16 LE
            var source = new InMemoryByteSource(enc.GetBytes("cat cat_ 1cat cat"));
            var options = new SearchOptions { WholeWord = true, UnitAlignment = 2 };
            Assert.Equal(new long[] { 0 * 2, 14 * 2 }, await SearchAll(source, enc.GetBytes("cat"), options));
        }

        [Fact]
        public async Task Search_WholeWord_Utf16Le_AcrossChunkBoundary_ReadsNeighbourUnit()
        {
            // A tiny chunk makes the neighbour code unit straddle the buffer edge; the per-byte unit read must
            // still reconstruct it, so the result is identical to the single-chunk scan.
            var enc = System.Text.Encoding.Unicode; // UTF-16 LE
            var source = new InMemoryByteSource(enc.GetBytes("scat cat"));
            var options = new SearchOptions { WholeWord = true, UnitAlignment = 2 };
            Assert.Equal(new long[] { 5 * 2 }, await SearchAll(source, enc.GetBytes("cat"), options, chunkSize: 4));
        }

        [Fact]
        public void FindLastBefore_WholeWord_Utf16Be_ExcludesEmbeddedViaCodeUnitNeighbour()
        {
            // Backward counterpart: in "cats cat" only the standalone "cat" (char 5) qualifies in UTF-16BE.
            var enc = System.Text.Encoding.BigEndianUnicode; // UTF-16 BE
            var source = new InMemoryByteSource(enc.GetBytes("cats cat"));
            var searcher = new TextSearcher(source);
            long? hit = searcher.FindLastBefore(long.MaxValue, enc.GetBytes("cat"),
                new SearchOptions { WholeWord = true, UnitAlignment = 2, BigEndian = true },
                TestContext.Current.CancellationToken);
            Assert.Equal(5 * 2, hit);
        }

        // ----- FindForward (synchronous bounded forward scan, used by the sparse line index) -----

        private static byte[] Ascii(string s) => System.Text.Encoding.ASCII.GetBytes(s);

        [Fact]
        public void FindForward_AppendsUpToMaxResults_Ascending()
        {
            var searcher = new TextSearcher(new InMemoryByteSource("a.b.c.d.e")); // '.' at 1,3,5,7
            var results = new List<long>();
            searcher.FindForward(0, Ascii("."), default, 3, results, TestContext.Current.CancellationToken);
            Assert.Equal(new long[] { 1, 3, 5 }, results); // bounded to maxResults, in order
        }

        [Fact]
        public void FindForward_StartsAtOffset_AndStopsAtEof()
        {
            var searcher = new TextSearcher(new InMemoryByteSource("a.b.c")); // '.' at 1,3
            var results = new List<long>();
            searcher.FindForward(2, Ascii("."), default, 10, results, TestContext.Current.CancellationToken);
            Assert.Equal(new long[] { 3 }, results); // only the '.' at/after offset 2, fewer than maxResults
        }

        [Fact]
        public void FindForward_AcrossChunkBoundary_FindsAll()
        {
            var searcher = new TextSearcher(new InMemoryByteSource("a.b.c.d.e.f"), chunkSize: 4); // '.' at 1,3,5,7,9
            var results = new List<long>();
            searcher.FindForward(0, Ascii("."), default, 100, results, TestContext.Current.CancellationToken);
            Assert.Equal(new long[] { 1, 3, 5, 7, 9 }, results);
        }

        [Fact]
        public void FindForward_RespectsUnitAlignment()
        {
            // "AxAxxA": 'x' at 1, 3, 4; alignment 2 keeps only the even-offset one (4).
            var searcher = new TextSearcher(new InMemoryByteSource("AxAxxA"));
            var results = new List<long>();
            searcher.FindForward(0, Ascii("x"), new SearchOptions { UnitAlignment = 2 }, 10, results,
                TestContext.Current.CancellationToken);
            Assert.Equal(new long[] { 4 }, results);
        }

        [Fact]
        public void FindForward_Span_WritesAscending_AndReturnsCount()
        {
            var searcher = new TextSearcher(new InMemoryByteSource("a.b.c.d.e")); // '.' at 1,3,5,7
            Span<long> dest = new long[10];
            int n = searcher.FindForward(0, Ascii("."), default, dest, TestContext.Current.CancellationToken);
            Assert.Equal(4, n);
            Assert.Equal(new long[] { 1, 3, 5, 7 }, dest[..n].ToArray());
        }

        [Fact]
        public void FindForward_Span_IsBoundedBySpanLength()
        {
            var searcher = new TextSearcher(new InMemoryByteSource("a.b.c.d.e")); // '.' at 1,3,5,7
            Span<long> dest = new long[2];
            int n = searcher.FindForward(0, Ascii("."), default, dest, TestContext.Current.CancellationToken);
            Assert.Equal(2, n); // capped at the span length
            Assert.Equal(new long[] { 1, 3 }, dest.ToArray());
        }

        [Fact]
        public void FindForward_Span_EmptyDestination_ReturnsZero()
        {
            var searcher = new TextSearcher(new InMemoryByteSource("a.b.c"));
            Assert.Equal(0, searcher.FindForward(0, Ascii("."), default, Span<long>.Empty,
                TestContext.Current.CancellationToken));
        }

        [Fact]
        public void FindForward_Span_MatchesListOverload_AcrossChunkBoundary()
        {
            // The two overloads share one scan core, so they must agree (incl. the chunk-boundary carry).
            var bySpan = new TextSearcher(new InMemoryByteSource("a.b.c.d.e.f"), chunkSize: 4); // '.' at 1,3,5,7,9
            var byList = new TextSearcher(new InMemoryByteSource("a.b.c.d.e.f"), chunkSize: 4);
            Span<long> dest = new long[100];
            var token = TestContext.Current.CancellationToken;
            int n = bySpan.FindForward(0, Ascii("."), default, dest, token);
            var list = new List<long>();
            byList.FindForward(0, Ascii("."), default, 100, list, token);
            Assert.Equal(list, dest[..n].ToArray());
            Assert.Equal(new long[] { 1, 3, 5, 7, 9 }, dest[..n].ToArray());
        }

        // ----- Bounded scan (endOffsetExclusive) -----

        [Fact]
        public async Task Search_EndOffsetExclusive_YieldsOnlyMatchesStartingBeforeTheBound()
        {
            var source = new InMemoryByteSource("ab..ab..ab..ab");
            var searcher = new TextSearcher(source);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                0, Ascii("ab"), default, token: TestContext.Current.CancellationToken, endOffsetExclusive: 8))
            {
                hits.Add(offset);
            }

            Assert.Equal(new long[] { 0, 4 }, hits); // the matches at 8 and 12 are at/after the bound
        }

        [Fact]
        public async Task Search_EndOffsetExclusive_StopsReadingInsteadOfFollowingAGrowingFile()
        {
            // The point of the bound: without it the read loop terminates only on a short read, so a file being
            // appended to keeps the scan going. Nothing after the bound matches here, so only the reads prove it.
            var source = new GrowableByteSource(new string('.', 4096) + "needle");
            var counting = new CountingByteSource(source);
            var searcher = new TextSearcher(counting, chunkSize: 64);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                0, Ascii("needle"), default, token: TestContext.Current.CancellationToken, endOffsetExclusive: 128))
            {
                hits.Add(offset);
            }

            Assert.Empty(hits);
            // 128 bytes over a 64-byte chunk is ~2-3 reads (plus the overlap tail), not the ~64 a full scan takes.
            Assert.InRange(counting.Reads, 1, 8);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task Search_EndOffsetExclusive_StillCompletesAMatchStraddlingTheBound(bool requireCompleteRead, bool useSnapshot)
        {
            // A match that STARTS before the bound must be found in full, so reads extend by the pattern
            // overlap. "needle" starts at 6 and runs to 12; the bound at 8 sits inside it.
            var source = new InMemoryByteSource("......needle......");
            var searcher = new TextSearcher(source);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                0, Ascii("needle"), default, token: TestContext.Current.CancellationToken, endOffsetExclusive: 8,
                requireCompleteRead: requireCompleteRead, snapshotLength: useSnapshot ? source.Length : null))
            {
                hits.Add(offset);
            }

            Assert.Equal(new long[] { 6 }, hits);
        }

        [Fact]
        public async Task Search_ExplicitSnapshot_DoesNotCompleteAMatchWithNewerBytes()
        {
            using var source = new GrowableByteSource("....nee");
            long snapshotLength = source.Length;
            source.Append("dle");
            source.RefreshLength();
            var searcher = new TextSearcher(source);

            var snapshotHits = new List<long>();
            var token = TestContext.Current.CancellationToken;
            await foreach (long offset in searcher.Search(
                0, Ascii("needle"), default, token: token, snapshotLength: snapshotLength))
            {
                snapshotHits.Add(offset);
            }
            Assert.Empty(snapshotHits);

            var liveHits = new List<long>();
            await foreach (long offset in searcher.Search(0, Ascii("needle"), default(SearchOptions), token: token))
            {
                liveHits.Add(offset);
            }
            Assert.Equal(new long[] { 4 }, liveHits);
        }

        [Fact]
        public async Task Search_WithoutABound_IsUnchanged()
        {
            // The default must behave exactly as before: scan to end of file.
            var source = new InMemoryByteSource("ab..ab..ab..ab");
            var searcher = new TextSearcher(source);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                0, Ascii("ab"), default(SearchOptions), token: TestContext.Current.CancellationToken))
            {
                hits.Add(offset);
            }

            Assert.Equal(new long[] { 0, 4, 8, 12 }, hits);
        }

        [Fact]
        public async Task Search_BoundAtOrBeforeStart_YieldsNothing()
        {
            var source = new InMemoryByteSource("abcabc");
            var searcher = new TextSearcher(source);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                2, Ascii("abc"), default, token: TestContext.Current.CancellationToken, endOffsetExclusive: 2))
            {
                hits.Add(offset);
            }

            Assert.Empty(hits);
        }

        [Fact]
        public async Task Search_EndOffsetExclusive_DoesNotReadPastTheSnapshotToCompleteAMatch()
        {
            // The overlap tail must not reach beyond the captured length. Here "nee" is all that existed when
            // the length was captured (7); "dle" arrived afterwards without a RefreshLength, exactly like a file
            // being appended to mid-scan. Reading the overlap past the snapshot would assemble a "needle" that
            // never existed in it and yield it, because the match START (4) is inside the bound.
            var source = new GrowableByteSource("....nee");
            Assert.Equal(7, source.Length);
            source.Append("dle"); // data is now "....needle", but Length still reports 7

            var searcher = new TextSearcher(source);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                0, Ascii("needle"), default, token: TestContext.Current.CancellationToken, endOffsetExclusive: 7))
            {
                hits.Add(offset);
            }

            Assert.Empty(hits);
        }

        [Fact]
        public async Task Search_WithoutABound_StillFollowsAGrowingFilePastItsCachedLength()
        {
            // The clamp above must not leak into the unbounded default: indexing relies on the read loop running
            // to the LIVE end of file, since the cached length goes stale as a file is appended to.
            var source = new GrowableByteSource("....nee");
            source.Append("dle"); // Length still reports 7

            var searcher = new TextSearcher(source);

            var hits = new List<long>();
            await foreach (long offset in searcher.Search(
                0, Ascii("needle"), default(SearchOptions), token: TestContext.Current.CancellationToken))
            {
                hits.Add(offset);
            }

            Assert.Equal(new long[] { 4 }, hits);
        }

        [Theory]
        [InlineData(7)]
        [InlineData(8)]
        [InlineData(16)]
        [InlineData(64)]
        [InlineData(1024)]
        public async Task Search_Bounded_IsExactlyTheUnboundedResultTruncatedAtTheBound(int chunkSize)
        {
            // The bound must not perturb matching itself. Sweeping the bound across every offset, for patterns
            // that stress the chunking (self-overlapping, longer than a chunk boundary, single byte), pins that
            // a bounded scan equals the unbounded scan filtered to the bound — so the carry/overlap handling
            // cannot be silently dropping or inventing a match near the boundary.
            string[] contents =
            {
                "aaaaaaaaaaaaaaaaaaaa",
                "abcabcabcabcabcabcabc",
                "..needle....needle..needle",
                "xx",
                new string('.', 40) + "needle" + new string('.', 40),
            };
            string[] patterns = { "a", "aa", "abc", "needle", "x" };
            var token = TestContext.Current.CancellationToken;

            foreach (string content in contents)
            {
                var source = new InMemoryByteSource(content);
                var searcher = new TextSearcher(source, chunkSize);

                foreach (string pattern in patterns)
                {
                    byte[] pat = Ascii(pattern);

                    var unbounded = new List<long>();
                    await foreach (long offset in searcher.Search(0, pat, default(SearchOptions), token: token))
                    {
                        unbounded.Add(offset);
                    }

                    for (long bound = 0; bound <= content.Length + 2; bound++)
                    {
                        var bounded = new List<long>();
                        await foreach (long offset in searcher.Search(0, pat, default, null, token, bound))
                        {
                            bounded.Add(offset);
                        }

                        long b = bound;
                        Assert.Equal(unbounded.Where(o => o < b).ToList(), bounded);
                    }
                }
            }
        }

        [Theory]
        [InlineData(7)]
        [InlineData(64)]
        public async Task Search_Bounded_WithOptions_IsExactlyTheUnboundedResultTruncatedAtTheBound(int chunkSize)
        {
            // Same property with the option flags on, so the bound cannot interact with the whole-word
            // neighbour reads (which peek outside the buffer) or the case folding.
            const string content = "Error err ERROR error_x erroring ERR error";
            var source = new InMemoryByteSource(content);
            var searcher = new TextSearcher(source, chunkSize);
            var options = new SearchOptions { IgnoreCase = true, WholeWord = true };
            byte[] pat = Ascii("error");
            var token = TestContext.Current.CancellationToken;

            var unbounded = new List<long>();
            await foreach (long offset in searcher.Search(0, pat, options, token: token))
            {
                unbounded.Add(offset);
            }
            Assert.NotEmpty(unbounded); // the property would be vacuous otherwise

            for (long bound = 0; bound <= content.Length + 2; bound++)
            {
                var bounded = new List<long>();
                await foreach (long offset in searcher.Search(0, pat, options, null, token, bound))
                {
                    bounded.Add(offset);
                }

                long b = bound;
                Assert.Equal(unbounded.Where(o => o < b).ToList(), bounded);
            }
        }

        // Counts positional reads so a test can assert a bounded scan stops early.
        private sealed class CountingByteSource : IByteSource
        {
            private readonly IByteSource inner;
            private int reads;

            public CountingByteSource(IByteSource inner) => this.inner = inner;

            public int Reads => Volatile.Read(ref reads);

            public long Length => inner.Length;

            public long RefreshLength() => inner.RefreshLength();

            public int Read(long offset, Span<byte> buffer)
            {
                Interlocked.Increment(ref reads);
                return inner.Read(offset, buffer);
            }

            public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken token = default)
            {
                Interlocked.Increment(ref reads);
                return inner.ReadAsync(offset, buffer, token);
            }

            public void Dispose() => inner.Dispose();
        }
    }
}
