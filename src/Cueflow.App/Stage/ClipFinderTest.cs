namespace Cueflow.Stage;

internal static class ClipFinderTest
{
    public static int Run()
    {
        int failed = 0;

        void Check(string name, bool ok, string? detail = null)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail is null ? "" : " — " + detail)}");
            if (!ok) failed++;
        }

        void Reject(string name, string artist, string title, string videoTitle, string channel = "", TimeSpan songDur = default, TimeSpan videoDur = default)
        {
            var score = ClipFinder.Judge(new ClipCandidate("id", videoTitle, channel, videoDur, 0), artist, title, songDur);
            Check(name, score is null, score is null ? null : $"expected reject, got {score}");
        }

        void Accept(string name, string artist, string title, string videoTitle, string channel = "", TimeSpan songDur = default, TimeSpan videoDur = default)
        {
            var score = ClipFinder.Judge(new ClipCandidate("id", videoTitle, channel, videoDur, 0), artist, title, songDur);
            Check(name, score is not null, score is not null ? $"score={score}" : "expected accept, got reject");
        }

        // Real wrong picks from log (all must be rejected)
        Reject("log_epolets", "Epolets", "Газлайт", "Epolets - Панічна агресія (Official video)", "Epolets");
        Reject("log_madamprime", "MadamPrime", "#LOST", "MadamPrime - ФЕТІШ (Official Music Video)", "MadamPrime");
        Reject("log_forcegng", "FORCEGNG", "Street Live", "FORCEGNG - Give Broke Nothing (Official Music Video)", "FORCEGNG");
        Reject("log_whitejunk", "WhiteJunk", "Близькі", "yourEy3s", "yourEy3s");
        Reject("log_ngvoi24", "ngvoi24", "Безлад в голові", "NGVOI24 - перегружений (Official Music Video)", "NGVOI24");
        Reject("log_mercurikill", "mercurikill", "Пропадать", "mercurikill - Моменти", "mercurikill");

        // Must be rejected: right title, wrong artist
        Reject("wrong_artist_mohyly", "mostel", "могили", "могили", "Some Other Band");

        // Must be accepted
        Accept("accept_yeat", "Yeat", "Keep Pushin", "Yeat - Keep Pushin (Music Video)", "Yeat");
        Accept("accept_mac_miller", "Mac Miller", "Self Care", "Mac Miller - Self Care", "Mac Miller");
        Accept("accept_tommy_richman", "Tommy Richman, Sexyy Red", "ACTIN UP WITH SEXYY RED", "Tommy Richman - ACTIN UP WITH SEXYY RED (Official Music Video)", "Tommy Richman");
        Accept("accept_kissesfromeldar", "kissesfromeldar", "26 розмір", "kissesfromeldar - 26 розмір", "kissesfromeldar");

        // Edge cases: whole-word matching
        Reject("whole_word_keep_vs_keeper", "Yeat", "Keep", "Yeat - Keeper (Official Video)", "Yeat");

        // Edge cases: title equals artist name
        Reject("title_eq_artist_other_song", "Скажи щось погане", "Скажи щось погане", "Скажи щось погане - Інша пісня (Official Video)", "Скажи щось погане");
        Accept("title_eq_artist_twice", "Скажи щось погане", "Скажи щось погане", "Скажи щось погане - Скажи щось погане (Official Video)", "Скажи щось погане");
        Accept("title_eq_artist_only_name", "Скажи щось погане", "Скажи щось погане", "Скажи щось погане", "Скажи щось погане");

        // Edge cases: lookalike letters (0->o, 1->l, 3->e, 7->t, $->s)
        Accept("lookalike_0_3_1_7_$", "Ke$ha", "LOVER", "Kesha - L0VER (Official Video)", "Kesha");
        Accept("lookalike_1_3_7", "Artist", "Let Me", "Ar7is7 - 13t Me (Official Video)", "Artist");

        // Edge cases: Topic channel and unwanted keywords
        Reject("reject_topic_channel", "Yeat", "Keep Pushin", "Keep Pushin", "Yeat - Topic");
        Reject("reject_lyric_video", "Yeat", "Keep Pushin", "Yeat - Keep Pushin (Official Lyric Video)", "Yeat");
        Reject("reject_sped_up", "Yeat", "Keep Pushin", "Yeat - Keep Pushin (Sped Up)", "Yeat");
        Accept("accept_unwanted_if_in_song", "Artist", "Live Forever", "Artist - Live Forever (Official Video)", "Artist");

        // Edge cases: duration ratio outside 0.6..2.0
        var threeMin = TimeSpan.FromMinutes(3);
        Reject("reject_too_short", "Yeat", "Keep Pushin", "Yeat - Keep Pushin (Official Video)", "Yeat", threeMin, TimeSpan.FromSeconds(60));
        Reject("reject_too_long", "Yeat", "Keep Pushin", "Yeat - Keep Pushin (Official Video)", "Yeat", threeMin, TimeSpan.FromSeconds(420));
        Accept("accept_good_duration", "Yeat", "Keep Pushin", "Yeat - Keep Pushin (Official Video)", "Yeat", threeMin, TimeSpan.FromSeconds(200));

        // Edge cases: no evidence (neither marker nor artist channel)
        Reject("reject_no_evidence", "Yeat", "Keep Pushin", "Yeat - Keep Pushin", "Random Fan Channel");

        // Ranking: artist channel + marker > artist channel without marker
        var withMarker = ClipFinder.Judge(new ClipCandidate("1", "Yeat - Keep Pushin (Official Video)", "Yeat", threeMin, 0), "Yeat", "Keep Pushin", threeMin);
        var noMarker = ClipFinder.Judge(new ClipCandidate("2", "Yeat - Keep Pushin", "Yeat", threeMin, 0), "Yeat", "Keep Pushin", threeMin);
        Check("rank_marker_beats_no_marker", withMarker is not null && noMarker is not null && withMarker > noMarker, $"{withMarker} > {noMarker}");

        // Live fallback: a performance of this song counts, a whole concert does not, an official video is not "live".
        bool Live(string videoTitle, string channel, TimeSpan videoDur) => ClipFinder.Judge(new ClipCandidate("l", videoTitle, channel, videoDur, 0), "Yeat", "Keep Pushin", threeMin, live: true) is not null;
        Check("live_accept_performance", Live("Yeat - Keep Pushin (Live at Rolling Loud)", "Rolling Loud", TimeSpan.FromSeconds(200)), "");
        Check("live_reject_full_concert", !Live("Yeat - Keep Pushin full concert live", "Fan", TimeSpan.FromMinutes(70)), "");
        Check("live_reject_no_marker", !Live("Yeat - Keep Pushin", "Yeat", TimeSpan.FromSeconds(200)), "");
        Check("live_reject_cover", !Live("Keep Pushin (Yeat cover) live", "Someone", TimeSpan.FromSeconds(200)), "");

        Console.WriteLine(failed == 0 ? "ALL CHECKS PASSED" : $"{failed} CHECK(S) FAILED");
        return failed == 0 ? 0 : 1;
    }
}
