using Markdig;
using Markdig.Helpers;
using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace PRDigest.NET;

internal static class HtmlGenerator
{
    private enum HtmlPageKind
    {
        Index, // outputs/index.html
        Daily, // outputs/yyyy/MM/dd.html
        Monthly, // outputs/yyyy/MM/index.html
        LabelIndex, // outputs/labels/index.html
        LabelPage, //outputs/labels/{label}/index.html
        Privacy, // outputs/privacy.html
    }

    // Escapes the HTML syntax characters but leaves Japanese as-is: HtmlEncoder.Default would turn
    // every character into a numeric reference and triple the size of the monthly page.
    private static readonly HtmlEncoder TextEncoder = HtmlEncoder.Create(UnicodeRanges.All);

    private static readonly SearchValues<char> AllowedLabelPathChars =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");

    private static readonly string[] PieSliceColors =
    [
        "#3066a5", "#d9ad86", "#21734a", "#d6a3e2", "#736521",
        "#e2a3c2", "#21706d", "#7fc74f", "#7848ca", "#e0a79e",
    ];

    private const int MaxPieSliceCount = 10;

    private const int MinPieSliceCount = 3;

    private const int OverviewClampChars = 200;

    private const int MonthlyContentCharsPerPullRequest = 1300;

    private const int MonthlyContentFixedChars = 8 * 1024;

    private static bool IsYearDirectoryName(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Length == 4)
        {
            var nameSpan = name.AsSpan();
            return nameSpan[0].IsDigit() && nameSpan[1].IsDigit() && nameSpan[2].IsDigit() && nameSpan[3].IsDigit();
        }
        return false;
    }

    private static bool IsDayHtmlFileName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path.AsSpan());
        return name.Length == 2 && name[0].IsDigit() && name[1].IsDigit();
    }

    public static string GenerateIndex(string outputsDir, ReadOnlySpan<ArchiveAnalysis> analyzedArchives)
    {
        var comparer = StringComparerOptions.DefaultComparer;

        var yearDirs = Directory.GetDirectories(outputsDir).Where(IsYearDirectoryName).OrderDescending(comparer).ToArray();
        var detailsBuilder = new DefaultInterpolatedStringHandler(0, 0);
        foreach (var yearDir in yearDirs)
        {
            var year = Path.GetFileName(yearDir);
            foreach (var monthDir in Directory.GetDirectories(yearDir).OrderDescending(comparer))
            {
                var month = Path.GetFileName(monthDir);
                detailsBuilder.AppendLiteral("<details>");
                detailsBuilder.AppendLiteral(Environment.NewLine);
                detailsBuilder.AppendLiteral("   <summary>");
                detailsBuilder.AppendLiteral(year);
                detailsBuilder.AppendLiteral("年");
                detailsBuilder.AppendLiteral(month);
                detailsBuilder.AppendLiteral("月");
                // The month page is reachable without expanding the day list.
                detailsBuilder.AppendLiteral("<a class=\"month-link\" href=\"./");
                detailsBuilder.AppendLiteral(year);
                detailsBuilder.AppendLiteral("/");
                detailsBuilder.AppendLiteral(month);
                detailsBuilder.AppendLiteral("/index.html\">ダイジェスト</a>");
                detailsBuilder.AppendLiteral("</summary>");
                detailsBuilder.AppendLiteral(Environment.NewLine);
                detailsBuilder.AppendLiteral($"   <ul class=\"daylist\">");
                detailsBuilder.AppendLiteral(Environment.NewLine);

                foreach (var htmlPath in Directory.GetFiles(monthDir, "*.html").Order(comparer))
                {
                    // Skip the month page itself: only dd.html files are day entries.
                    if (!IsDayHtmlFileName(htmlPath)) continue;

                    detailsBuilder.AppendLiteral($"     <li class=\"dayitem\"><a href=\"./");
                    detailsBuilder.AppendLiteral(year);
                    detailsBuilder.AppendLiteral("/");
                    detailsBuilder.AppendLiteral(month);
                    detailsBuilder.AppendLiteral("/");
                    detailsBuilder.AppendLiteral(Path.GetFileName(htmlPath));
                    detailsBuilder.AppendLiteral("\">");
                    detailsBuilder.AppendLiteral(year);
                    detailsBuilder.AppendLiteral("年");
                    detailsBuilder.AppendLiteral(month);
                    detailsBuilder.AppendLiteral("月");
                    detailsBuilder.AppendLiteral(Path.GetFileNameWithoutExtension(htmlPath));
                    detailsBuilder.AppendLiteral("日</a> </li>");
                    detailsBuilder.AppendLiteral(Environment.NewLine);
                }

                detailsBuilder.AppendLiteral("   </ul>");
                detailsBuilder.AppendLiteral(Environment.NewLine);
                detailsBuilder.AppendLiteral("</details>");
                detailsBuilder.AppendLiteral(Environment.NewLine);
            }
        }

        var latestPullRequestInfo = "";
        var latestYearDir = yearDirs.Length > 0 ? yearDirs[0] : null;
        if (!string.IsNullOrWhiteSpace(latestYearDir))
        {

            var lastedYear = Path.GetFileName(latestYearDir);
            var lastedMonthDirs = Directory.GetDirectories(latestYearDir!).OrderDescending(comparer).FirstOrDefault();
            var lastedMonth = Path.GetFileName(lastedMonthDirs);
            var lastedDayHtmlPath = Directory.GetFiles(lastedMonthDirs!, "*.html").Where(IsDayHtmlFileName).OrderDescending(comparer).FirstOrDefault();

            var lastedDay = Path.GetFileNameWithoutExtension(lastedDayHtmlPath);

            PullRequestAnalyzer.AnalysisResults? analyzerResult = null;
            foreach (var archive in analyzedArchives)
            {
                if (archive.Day == lastedDay && archive.Month == lastedMonth && archive.Year == lastedYear)
                {
                    analyzerResult = archive.Result;
                    break;
                }
            }

            var statsHtml = "";
            if (analyzerResult is not null)
            {

                statsHtml = $"""
                                <div class="stats-grid">
                                    <div class="stat-card">
                                        <div class="stat-value">{analyzerResult.PullRequestTotalCount}</div>
                                        <div class="stat-label">PR 数（Total）</div>
                                    </div>
                                    <div class="stat-card">
                                        <div class="stat-value">{analyzerResult.PullRequestCountForCommunity}</div>
                                        <div class="stat-label">PR 数（Community）</div>
                                    </div>
                                    <div class="stat-card">
                                        <div class="stat-value">{analyzerResult.PullRequestCountForAiAgent}</div>
                                        <div class="stat-label">PR 数（AI Agent）</div>
                                    </div>
                                    <div class="stat-card">
                                        <div class="stat-value">{analyzerResult.PullRequestCountForBot}</div>
                                        <div class="stat-label">PR 数（Bot）</div>
                                    </div>
                                </div>
                                <div class="stats-label-row">
                                    <div class="stat-card stat-card-label">
                                        <div class="stat-value">{analyzerResult.LabelCount}</div>
                                        <div class="stat-label">ラベルタイプ数</div>
                                    </div>
                                </div>
                """;
            }

            latestPullRequestInfo = $"""
                            <h2>最新のダイジェスト</h2>
                            <p><a href="./{lastedYear}/{lastedMonth}/{Path.GetFileName(lastedDayHtmlPath)}">{lastedYear}年{lastedMonth}月{Path.GetFileNameWithoutExtension(lastedDayHtmlPath)}日</a></p>
                            {statsHtml}
                            <h2>ラベルから探す</h2>
                            <p><a href="./labels/index.html">全ラベル一覧</a></p>
                            <h2>過去の月別ダイジェスト</h2>
                            """;
        }

        return GenerateTemplateHtml(
            pageKind: HtmlPageKind.Index,
            title: $"PR Digest.NET",
            subTitle: "dotnet/runtimeにマージされたPull RequestをAIで日本語要約",
            content: latestPullRequestInfo + detailsBuilder.ToStringAndClear(),
            viewScript: GenerateViewScript(),
            floatingTocHtml: "",
            floatingTocScript: "");
    }

    public static string GenerateHtmlFromMarkdown(string year, string month, string day, string markdownContent)
    {
        return GenerateHtmlFromMarkdown(year, month, day, markdownContent, out _);
    }

    public static string GenerateHtmlFromMarkdown(string year, string month, string day, string markdownContent, out PullRequestAnalyzer.AnalysisResults analysis)
    {
        var document = Markdown.Parse(markdownContent, MarkdownOptions.Pipeline);

        // Before rendering: an unquoted List<T> in a summary would otherwise vanish as an unknown tag.
        PullRequestAnalyzer.EscapeStrayHtml(document);
        var contentHtml = Markdown.ToHtml(document, MarkdownOptions.Pipeline);

        // Split contentHtml into TOC part and PR details part
        // The TOC ends after </ol>, then a <hr /> separates it from PR details
        var contentSpan = contentHtml.AsSpan();
        var tocEndIndex = contentSpan.IndexOf("</ol>", StringComparison.Ordinal);
        ReadOnlySpan<char> tocHtml;
        ReadOnlySpan<char> prDetailsHtml;

        if (tocEndIndex >= 0)
        {
            tocEndIndex += "</ol>".Length;
            var hrIndex = contentSpan[tocEndIndex..].IndexOf("<hr", StringComparison.Ordinal);
            if (hrIndex >= 0)
            {
                tocHtml = contentSpan[..tocEndIndex];
                prDetailsHtml = contentSpan[(tocEndIndex + hrIndex)..];
            }
            else
            {
                tocHtml = contentSpan[..tocEndIndex];
                prDetailsHtml = contentSpan[tocEndIndex..];
            }
        }
        else
        {
            // Fallback: no split possible
            tocHtml = contentHtml;
            prDetailsHtml = "";
        }

        var analyzerResult = PullRequestAnalyzer.Analyze(document);
        analysis = analyzerResult;
        var categoryViewHtml = GenerateCategorizedTocHtml(analyzerResult);
        var labelViewHtml = GenerateLabelViewHtml(analyzerResult);

        // Extract <ol> part from tocHtml for floating TOC
        var floatingTocSpan = tocHtml;
        var olStart = floatingTocSpan.IndexOf("<ol>", StringComparison.Ordinal);
        var floatingTocOlHtml = olStart >= 0 ? floatingTocSpan[olStart..].ToString() : "";

        var floatingTocHtml = string.IsNullOrEmpty(floatingTocOlHtml) ? "" : $"""
<div id="floating-toc" class="floating-toc">
  <div class="floating-toc-header">目次</div>
  <nav class="floating-toc-nav">
    {floatingTocOlHtml}
  </nav>
</div>
<div id="toc-backdrop" class="toc-backdrop"></div>
""";

        // The daily page sits next to the monthly page (outputs/yyyy/MM/index.html), so both links are relative.
        var content = $"""
      <nav class="day-breadcrumb" aria-label="パンくずリスト">
        <a href="../../index.html">ホーム</a><span class="day-breadcrumb-sep" aria-hidden="true">›</span><a href="./index.html">{year}年{month}月</a><span class="day-breadcrumb-sep" aria-hidden="true">›</span><span aria-current="page">{day}日</span>
      </nav>
      <h2>注意点</h2>
      <p>このページは、<a href="https://github.com/dotnet/runtime">dotnet/runtime</a>リポジトリにマージされたPull Requestを自動的に収集し、その内容をAIが要約した内容を表示しています。そのため、必ずしも正確な要約ではない場合があります。</p>
      <hr>
      <div class="view-tabs">
        <button class="view-tab active" data-view="list">一覧</button>
        <button class="view-tab" data-view="category">カテゴリ別</button>
        <button class="view-tab" data-view="label">ラベル別</button>
      </div>
      <div id="list-view" class="view-panel">
        {tocHtml}
      </div>
      <div id="category-view" class="view-panel" style="display:none">
        {categoryViewHtml}
      </div>
      <div id="label-view" class="view-panel" style="display:none">
        {labelViewHtml}
      </div>
      {prDetailsHtml}
""";

        return GenerateTemplateHtml(
            pageKind: HtmlPageKind.Daily,
            title: $"Pull Request on {year}年{month}月{day}日",
            subTitle: "dotnet/runtimeにマージされたPull RequestをAIで日本語要約", 
            content: content,
            viewScript: GenerateViewScript() + GenerateTableScrollScript(contentHtml),
            floatingTocHtml: floatingTocHtml,
            floatingTocScript: GenerateFloatingTocScript());
    }

    private static string GenerateLabelViewHtml(PullRequestAnalyzer.AnalysisResults analyzerResult)
    {
        if (analyzerResult.LabelCount == 0)
            return "<p>ラベル情報がありません。</p>";

        var builder = new DefaultInterpolatedStringHandler(0, 0);

        // Ordered by PR count, then by name so a tie never reorders the groups between builds.
        var ranked = analyzerResult.LabelMap
            .OrderByDescending(kv => kv.Value.Length)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .ToArray();

        AppendDailyLabelPieFigure(ref builder, analyzerResult, ranked);

        builder.AppendLiteral("<h3>ラベル別PR一覧</h3>");
        builder.AppendLiteral(Environment.NewLine);

        foreach (var (labelName, metadataList) in ranked)
        {
            builder.AppendLiteral("<details class=\"label-group\">");
            builder.AppendLiteral(Environment.NewLine);
            builder.AppendLiteral($"  <summary class=\"label-group-summary\"><span");
            if (analyzerResult.LabelColorGroups.TryGetValue(labelName, out var color))
            {
                builder.AppendLiteral(" style=\"background-color: ");
                builder.AppendLiteral(color);
                builder.AppendLiteral("; color: ");
                builder.AppendLiteral(GitHubLabalColor.GetFontColor(color));
                builder.AppendLiteral("; display: inline-block; padding: 0 7px; font-size: 12px; font-weight: 500; line-height: 18px; border-radius: 2em; border: 1px solid transparent;\"");
            }
            builder.AppendLiteral(">");
            builder.AppendLiteral(labelName);
            builder.AppendLiteral("</span> <span class=\"label-pr-count\">(");
            builder.AppendFormatted(metadataList.Length);
            builder.AppendLiteral(" PRs)</span></summary>");
            builder.AppendFormatted(Environment.NewLine);

            builder.AppendLiteral("  <ol class=\"label-pr-list\">");
            builder.AppendLiteral(Environment.NewLine);

            foreach (var metadata in metadataList)
            {
                AppendHeadingListItem(ref builder, metadata);
            }

            builder.AppendLiteral("  </ol>");
            builder.AppendLiteral(Environment.NewLine);
            builder.AppendLiteral("</details>");
            builder.AppendLiteral(Environment.NewLine);
        }

        return builder.ToStringAndClear();
    }

    private static void AppendDailyLabelPieFigure(
        ref DefaultInterpolatedStringHandler builder,
        PullRequestAnalyzer.AnalysisResults analyzerResult,
        KeyValuePair<string, ImmutableArray<PullRequestAnalyzer.Metadata>>[] ranked)
    {
        var sliceCount = Math.Min(MaxPieSliceCount, ranked.Length);
        if (ranked.Length > MaxPieSliceCount)
        {
            var tiedCount = ranked[MaxPieSliceCount - 1].Value.Length;
            if (ranked[MaxPieSliceCount].Value.Length == tiedCount)
            {
                sliceCount = 0;
                while (sliceCount < ranked.Length && ranked[sliceCount].Value.Length > tiedCount)
                {
                    sliceCount++;
                }
            }
        }

        if (sliceCount < MinPieSliceCount)
            return;

        var grandTotal = 0;
        foreach (var (_, metadataList) in ranked)
        {
            grandTotal += metadataList.Length;
        }

        var slices = new (string Label, string? Color, int Count)[sliceCount];
        var shownTotal = 0;
        for (var i = 0; i < sliceCount; i++)
        {
            var (label, metadataList) = ranked[i];
            slices[i] = (label, analyzerResult.LabelColorGroups.GetValueOrDefault(label), metadataList.Length);
            shownTotal += metadataList.Length;
        }

        // Daily pages sit at outputs/yyyy/MM/dd.html, the same depth the markdown's label links use.
        var pieHtml = GenerateLabelPieFigure(slices, grandTotal, shownTotal,"../../labels/");
        if (pieHtml.Length == 0)
            return;

        builder.AppendLiteral("<h3>ラベル別 Pull Request 数（上位");
        builder.AppendFormatted(sliceCount);
        builder.AppendLiteral("）</h3>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral(pieHtml);
    }

    private static string GenerateCategorizedTocHtml(PullRequestAnalyzer.AnalysisResults analyzerResult)
    {
        var builder = new DefaultInterpolatedStringHandler(0, 0);
        builder.AppendLiteral($"<h3>カテゴリ別PR一覧</h3>");
        builder.AppendLiteral(Environment.NewLine);

        // Community PRs (expanded)
        var communityCount = analyzerResult.CommunityPullRequestMetadataSpan.Length;
        builder.AppendLiteral($"<details class=\"label-group\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral($"  <summary class=\"label-group-summary\">Community PRs <span class=\"label-pr-count\">(");
        builder.AppendFormatted(communityCount);
        builder.AppendLiteral(" PRs)</span></summary>");
        builder.AppendFormatted(Environment.NewLine);

        builder.AppendLiteral($"  <ol class=\"label-pr-list\">");
        builder.AppendLiteral(Environment.NewLine);

        foreach (var heading in analyzerResult.CommunityPullRequestMetadataSpan)
        {
            AppendHeadingListItem(ref builder, heading);
        }
        builder.AppendLiteral("  </ol>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</details>");
        builder.AppendLiteral(Environment.NewLine);

        // AI Agent PRs (collapsed)
        var aiAgentCount = analyzerResult.AgentPullRequestMetadataSpan.Length;
        builder.AppendLiteral("<details class=\"label-group\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <summary class=\"label-group-summary\">AI Agent PRs <span class=\"label-pr-count\">(");
        builder.AppendFormatted(aiAgentCount);
        builder.AppendLiteral(" PRs)</span></summary>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <ol class=\"label-pr-list\">");
        builder.AppendLiteral(Environment.NewLine);
        foreach (var heading in analyzerResult.AgentPullRequestMetadataSpan)
        {
            AppendHeadingListItem(ref builder, heading);
        }
        builder.AppendLiteral("  </ol>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</details>");
        builder.AppendLiteral(Environment.NewLine);

        // Bot PRs (collapsed)
        var botCount = analyzerResult.BotPullRequestMetadataSpan.Length;
        builder.AppendLiteral("<details class=\"label-group\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral($"  <summary class=\"label-group-summary\">Bot PRs <span class=\"label-pr-count\">(");
        builder.AppendFormatted(botCount);
        builder.AppendLiteral(" PRs)</span></summary>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <ol class=\"label-pr-list\">");
        builder.AppendLiteral(Environment.NewLine);
        foreach (var heading in analyzerResult.BotPullRequestMetadataSpan)
        {
            AppendHeadingListItem(ref builder, heading);
        }
        builder.AppendLiteral("  </ol>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</details>");
        builder.AppendLiteral(Environment.NewLine);

        return builder.ToStringAndClear();
    }

    private static void AppendHeadingListItem(ref DefaultInterpolatedStringHandler builder, PullRequestAnalyzer.Metadata metadata)
    {
        var text = HtmlEncoder.Default.Encode(metadata.TitleText);
        builder.AppendLiteral($"    <li><a href=\"#");
        builder.AppendLiteral(metadata.PullRequestNumber);
        builder.AppendLiteral("\">");
        builder.AppendLiteral(text);
        builder.AppendLiteral("</a></li>");
        builder.AppendLiteral(Environment.NewLine);
    }

    public static string GenerateLabelIndexHtml(Dictionary<string, LabelPullRequestInfo> labels)
    {
        var builder = new DefaultInterpolatedStringHandler(0, 0);
        builder.AppendLiteral("<p>各ラベルをクリックすると、そのラベルが付いた Pull Request の一覧を表示します。</p>");
        builder.AppendLiteral(Environment.NewLine);

        if (labels.Count == 0)
        {
            builder.AppendLiteral("<p>ラベル情報がありません。</p>");
            return GenerateLabelPage(HtmlPageKind.LabelIndex, "ラベル一覧", builder.ToStringAndClear());
        }

        var grandTotal = 0;
        foreach (var (_, info) in labels)
        {
            grandTotal += info.Entries.Count;
        }

        // Ordered by PR count, then by name so a tie never reorders the chart between builds.
        var ranked = labels
            .OrderByDescending(kv => kv.Value.Entries.Count)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(MaxPieSliceCount)
            .Select(kv => (kv.Key, kv.Value.Color, kv.Value.Entries.Count))
            .ToArray();

        var shownTotal = 0;
        foreach (var slice in ranked)
        {
            shownTotal += slice.Count;
        }

        var pieHtml = GenerateLabelPieFigure(ranked, grandTotal, shownTotal, "./");
        if (pieHtml.Length > 0)
        {
            builder.AppendLiteral("<h2>ラベル別 Pull Request 数（上位");
            builder.AppendFormatted(ranked.Length);
            builder.AppendLiteral("）</h2>");
            builder.AppendLiteral(Environment.NewLine);
            builder.AppendLiteral(pieHtml);
        }

        builder.AppendLiteral("<table class=\"label-index-table\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <thead><tr><th class=\"sortable\" data-sort-type=\"text\">ラベル</th><th class=\"sortable\" data-sort-type=\"number\">PR数</th></tr></thead>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <tbody>");
        builder.AppendLiteral(Environment.NewLine);
        foreach (var (key, value) in labels.OrderBy(kv => kv.Key))
        {
            var label = key;
            var color = value.Color;
            var count = value.Entries.Count;

            var encodedLabel = HtmlEncoder.Default.Encode(label);
            builder.AppendLiteral("    <tr><td data-sort=\"");
            builder.AppendLiteral(encodedLabel);
            builder.AppendLiteral("\"><a style=\"text-decoration:none;\" href=\"./");
            builder.AppendLiteral(SanitizeLabelForPath(label));
            builder.AppendLiteral("/index.html\"><span");
            AppendIndexBadgeStyle(ref builder, color);
            builder.AppendLiteral(">");
            builder.AppendLiteral(encodedLabel);
            builder.AppendLiteral("</span></a></td><td class=\"label-pr-count\" data-sort=\"");
            builder.AppendFormatted(count);
            builder.AppendLiteral("\">");
            builder.AppendFormatted(count);
            builder.AppendLiteral(" PRs</td></tr>");
            builder.AppendLiteral(Environment.NewLine);
        }
        builder.AppendLiteral("  </tbody>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</table>");
        builder.AppendLiteral(Environment.NewLine);

        return GenerateLabelPage(HtmlPageKind.LabelIndex, "ラベル一覧", builder.ToStringAndClear(), GenerateLabelSortScript());
    }

    private static string GenerateLabelPieFigure(
        ReadOnlySpan<(string Label, string? Color, int Count)> slices,
        int grandTotal,
        int shownTotal,
        string labelHrefPrefix)
    {
        const double CenterX = 150d;
        const double CenterY = 150d;
        const double OuterRadius = 140d;
        const double InnerRadius = 78d;

        if (slices.Length < MinPieSliceCount || shownTotal == 0)
        {
            return string.Empty;
        }

        // Accumulated once so the last slice closes exactly on 2π instead of drifting.
        Span<double> angles = stackalloc double[slices.Length + 1];
        var accumulated = 0;
        angles[0] = 0d;
        for (var i = 0; i < slices.Length; i++)
        {
            accumulated += slices[i].Count;
            angles[i + 1] = 2d * Math.PI * accumulated / shownTotal;
        }

        // Path coordinates go through the invariant culture: a comma decimal separator would
        // silently break every slice.
        var builder = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        builder.AppendLiteral("<figure class=\"label-pie-figure\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <div class=\"label-pie-body\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("    <svg class=\"label-pie\" viewBox=\"0 0 300 300\" role=\"img\" aria-labelledby=\"label-pie-title\" aria-describedby=\"label-pie-desc\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("      <title id=\"label-pie-title\">ラベル別 Pull Request 数の上位");
        builder.AppendFormatted(slices.Length);
        builder.AppendLiteral("</title>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("      <desc id=\"label-pie-desc\">上位");
        builder.AppendFormatted(slices.Length);
        builder.AppendLiteral("件の合計");
        builder.AppendFormatted(shownTotal);
        builder.AppendLiteral("件を100%とした内訳です。各スライスの番号は凡例の番号に対応します。ラベルごとの件数は凡例を参照してください。</desc>");
        builder.AppendLiteral(Environment.NewLine);

        for (var i = 0; i < slices.Length; i++)
        {
            var start = angles[i];
            var end = angles[i + 1];
            var largeArc = end - start > Math.PI ? " 1 " : " 0 ";

            builder.AppendLiteral("      <path class=\"label-pie-slice\" fill=\"");
            builder.AppendLiteral(PieSliceColors[i]);
            builder.AppendLiteral("\" d=\"M ");
            AppendPolarPoint(ref builder, CenterX, CenterY, OuterRadius, start);
            builder.AppendLiteral(" A ");
            builder.AppendFormatted(OuterRadius);
            builder.AppendLiteral(" ");
            builder.AppendFormatted(OuterRadius);
            builder.AppendLiteral(" 0");
            builder.AppendLiteral(largeArc);
            builder.AppendLiteral("1 ");
            AppendPolarPoint(ref builder, CenterX, CenterY, OuterRadius, end);
            builder.AppendLiteral(" L ");
            AppendPolarPoint(ref builder, CenterX, CenterY, InnerRadius, end);
            builder.AppendLiteral(" A ");
            builder.AppendFormatted(InnerRadius);
            builder.AppendLiteral(" ");
            builder.AppendFormatted(InnerRadius);
            builder.AppendLiteral(" 0");
            builder.AppendLiteral(largeArc);
            builder.AppendLiteral("0 ");
            AppendPolarPoint(ref builder, CenterX, CenterY, InnerRadius, start);
            builder.AppendLiteral(" Z\"><title>");
            builder.AppendFormatted(i + 1);
            builder.AppendLiteral(". ");
            builder.AppendLiteral(HtmlEncoder.Default.Encode(slices[i].Label));
            builder.AppendLiteral(" — ");
            builder.AppendFormatted(slices[i].Count);
            builder.AppendLiteral(" PRs (");
            builder.AppendFormatted(slices[i].Count * 100d / shownTotal, "0.0");
            builder.AppendLiteral("%)</title></path>");
            builder.AppendLiteral(Environment.NewLine);
        }

        // Numbers come after every slice so a neighbouring stroke cannot paint over them.
        for (var i = 0; i < slices.Length; i++)
        {
            var middleAngle = (angles[i] + angles[i + 1]) / 2d;

            builder.AppendLiteral("      <text class=\"label-pie-number\" aria-hidden=\"true\" fill=\"");
            builder.AppendLiteral(PieSliceNumberColor(i));
            builder.AppendLiteral("\" x=\"");
            builder.AppendFormatted(CenterX + (Math.Sin(middleAngle) * ((OuterRadius + InnerRadius) / 2d)), "0.##");
            builder.AppendLiteral("\" y=\"");
            builder.AppendFormatted(CenterY - (Math.Cos(middleAngle) * ((OuterRadius + InnerRadius) / 2d)), "0.##");
            builder.AppendLiteral("\">");
            builder.AppendFormatted(i + 1);
            builder.AppendLiteral("</text>");
            builder.AppendLiteral(Environment.NewLine);
        }

        builder.AppendLiteral("      <text class=\"label-pie-total\" aria-hidden=\"true\" x=\"");
        builder.AppendFormatted(CenterX);
        builder.AppendLiteral("\" y=\"");
        builder.AppendFormatted(CenterY - 2d);
        builder.AppendLiteral("\">");
        builder.AppendFormatted(shownTotal);
        builder.AppendLiteral("</text>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("      <text class=\"label-pie-total-label\" aria-hidden=\"true\" x=\"");
        builder.AppendFormatted(CenterX);
        builder.AppendLiteral("\" y=\"");
        builder.AppendFormatted(CenterY + 20d);
        builder.AppendLiteral("\">上位");
        builder.AppendFormatted(slices.Length);
        builder.AppendLiteral("件の合計</text>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("    </svg>");
        builder.AppendLiteral(Environment.NewLine);

        // The legend lives outside the SVG so browser font sizing, wrapping, text selection and
        // focus rings all behave normally. It also carries the only links: repeating them on the
        // slices would double the tab stops and read every label out twice.
        // The rows are laid out by the <ol> itself (the <li> elements are display: contents), which
        // costs the list its implicit roles in some browsers — hence the explicit ones.
        builder.AppendLiteral("    <ol class=\"label-pie-legend\" role=\"list\">");
        builder.AppendLiteral(Environment.NewLine);
        for (var i = 0; i < slices.Length; i++)
        {
            var (label, color, count) = slices[i];
            var encodedLabel = HtmlEncoder.Default.Encode(label);

            builder.AppendLiteral("      <li role=\"listitem\"><span class=\"label-pie-no\" aria-hidden=\"true\" style=\"background-color: ");
            builder.AppendLiteral(PieSliceColors[i]);
            builder.AppendLiteral("; color: ");
            builder.AppendLiteral(PieSliceNumberColor(i));
            builder.AppendLiteral(";\">");
            builder.AppendFormatted(i + 1);
            builder.AppendLiteral("</span><a href=\"");
            builder.AppendLiteral(labelHrefPrefix);
            builder.AppendLiteral(SanitizeLabelForPath(label));
            builder.AppendLiteral("/index.html\"><span");
            AppendIndexBadgeStyle(ref builder, color);
            builder.AppendLiteral(">");
            builder.AppendLiteral(encodedLabel);
            builder.AppendLiteral("</span></a><span class=\"label-pie-count\">");
            builder.AppendFormatted(count);
            builder.AppendLiteral("<span class=\"label-pie-unit\"> PRs</span></span><span class=\"label-pie-pct\">");
            builder.AppendFormatted(count * 100d / shownTotal, "0.0");
            builder.AppendLiteral("%</span></li>");
            builder.AppendLiteral(Environment.NewLine);
        }
        builder.AppendLiteral("    </ol>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  </div>");
        builder.AppendLiteral(Environment.NewLine);

        builder.AppendLiteral("  <figcaption>上位");
        builder.AppendFormatted(slices.Length);
        builder.AppendLiteral("件で全");
        builder.AppendFormatted(grandTotal);
        builder.AppendLiteral("件中");
        builder.AppendFormatted(shownTotal);
        builder.AppendLiteral("件（");
        builder.AppendFormatted(shownTotal * 100d / grandTotal, "0.0");
        builder.AppendLiteral("%）を占めます。ラベルは1つの Pull Request に複数付くため、比率は PR 数ではなくラベル付与の延べ数に対するものです。</figcaption>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</figure>");
        builder.AppendLiteral(Environment.NewLine);

        return builder.ToStringAndClear();
    }

    private static void AppendPolarPoint(ref DefaultInterpolatedStringHandler builder, double centerX, double centerY, double radius, double angle)
    {
        builder.AppendFormatted(centerX + (Math.Sin(angle) * radius), "0.##");
        builder.AppendLiteral(" ");
        builder.AppendFormatted(centerY - (Math.Cos(angle) * radius), "0.##");
    }

    private static string PieSliceNumberColor(int index)
    {
        return (index & 1) == 0 ? "#ffffff" : "#000000";
    }

    // Client-side column sorting for the labels/index.html table — no third-party library.
    // Clicking a header reorders the <tbody> rows by that column's data-sort value (text via
    // localeCompare, number via parseFloat) and toggles ascending/descending on repeat clicks.
    private static string GenerateLabelSortScript()
    {
        return """
<script>
document.addEventListener('DOMContentLoaded', function() {
  var table = document.querySelector('table.label-index-table');
  if (!table || !table.tBodies.length) return;
  var tbody = table.tBodies[0];
  var headers = Array.prototype.slice.call(table.querySelectorAll('thead th.sortable'));
  var sortedIndex = 0;   // server pre-sorts by label name ascending
  var ascending = true;

  function cellValue(row, index) {
    var cell = row.cells[index];
    var v = cell.getAttribute('data-sort');
    return v !== null ? v : cell.textContent;
  }

  function sortBy(index, type, asc) {
    var rows = Array.prototype.slice.call(tbody.rows);
    rows.sort(function(a, b) {
      var av = cellValue(a, index), bv = cellValue(b, index);
      var cmp = type === 'number'
        ? (parseFloat(av) || 0) - (parseFloat(bv) || 0)
        : av.localeCompare(bv);
      return asc ? cmp : -cmp;
    });
    var frag = document.createDocumentFragment();
    rows.forEach(function(row) { frag.appendChild(row); });
    tbody.appendChild(frag);
  }

  function updateIndicators() {
    headers.forEach(function(th, index) {
      th.classList.remove('sort-asc', 'sort-desc');
      if (index === sortedIndex) th.classList.add(ascending ? 'sort-asc' : 'sort-desc');
    });
  }

  headers.forEach(function(th, index) {
    th.addEventListener('click', function() {
      var type = th.getAttribute('data-sort-type') || 'text';
      if (sortedIndex === index) {
        ascending = !ascending;
      } else {
        sortedIndex = index;
        ascending = type !== 'number';   // text: ascending first, number: descending first
      }
      sortBy(index, type, ascending);
      updateIndicators();
    });
  });

  updateIndicators();   // reflect the initial (label name ascending) order
});
</script>
""";
    }

    public static string GenerateLabelPageHtml(string label, LabelPullRequestInfo labelAggregate)
    {
        var ordered = labelAggregate.Entries
            .OrderByDescending(static e => e.metadata.MergedAt)
            .ThenByDescending(static e => int.TryParse(e.metadata.PullRequestNumber, out var n) ? n : 0)
            .ToArray();

        var builder = new DefaultInterpolatedStringHandler(0, 0);
        builder.AppendLiteral("<p><a href=\"../index.html\">ラベル一覧へ戻る</a></p>");
        builder.AppendLiteral(Environment.NewLine);

        builder.AppendLiteral("<p>ラベル: ");
        builder.AppendLiteral(HtmlEncoder.Default.Encode(label));
        builder.AppendLiteral(" の Pull Request の一覧を表示します。上から新しい順に表示されています。</p>");
        builder.AppendLiteral(Environment.NewLine);

        builder.AppendLiteral("<ol class=\"label-pr-list\">");
        builder.AppendLiteral(Environment.NewLine);
        foreach (var (target, md) in ordered)
        {
            // Relative link from outputs/labels/{label}/ back to the daily page: ../../yyyy/MM/dd.html#PR番号
            builder.AppendLiteral("  <li><a href=\"../../");
            builder.AppendLiteral(target);
            builder.AppendLiteral(".html#");
            builder.AppendLiteral(md.PullRequestNumber);
            builder.AppendLiteral("\">");
            builder.AppendLiteral(HtmlEncoder.Default.Encode(md.TitleText));
            builder.AppendLiteral("</a></li>");
            builder.AppendLiteral(Environment.NewLine);
        }
        builder.AppendLiteral("</ol>");
        builder.AppendLiteral(Environment.NewLine);

        return GenerateLabelPage(HtmlPageKind.LabelPage, $"ラベル: {HtmlEncoder.Default.Encode(label)}", builder.ToStringAndClear(), GenerateScrollToTopHtml());
    }

    public static string GenerateMonthlyPageHtml(string year, string month, ReadOnlySpan<(string Day, PullRequestAnalyzer.AnalysisResults Result)> days)
    {
        var totalCount = 0;
        var communityCount = 0;
        var agentCount = 0;
        var botCount = 0;
        var labelTotals = new Dictionary<string, int>(256);
        var labelColors = new Dictionary<string, string>(256);

        foreach (var (_, result) in days)
        {
            totalCount += result.PullRequestTotalCount;
            communityCount += result.PullRequestCountForCommunity;
            agentCount += result.PullRequestCountForAiAgent;
            botCount += result.PullRequestCountForBot;

            foreach (var (label, metadataList) in result.LabelMap)
            {
                ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(labelTotals, label, out _);
                count += metadataList.Length;

                if (result.LabelColorGroups.TryGetValue(label, out var color))
                {
                    ref var labelColor = ref CollectionsMarshal.GetValueRefOrAddDefault(labelColors, label, out _);
                    labelColor = color;
                }
            }
        }

        // The literal-length hint sizes the initial buffer. A month runs to ~1,100 chars per PR, so
        // renting that up front skips the dozen doubling steps (and the intermediate pooled
        // arrays each of them leaves behind) that a 256-char start would go through.
        var builder = new DefaultInterpolatedStringHandler(MonthlyContentCharsPerPullRequest * totalCount + MonthlyContentFixedChars, 0);
        builder.AppendLiteral("<p><a href=\"../../index.html\">← アーカイブ一覧へ戻る</a></p>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("<p>このページは、<a href=\"https://github.com/dotnet/runtime\">dotnet/runtime</a>リポジトリにマージされたPull Requestを自動的に収集し、その内容をAIが要約した内容を表示しています。そのため、必ずしも正確な要約ではない場合があります。</p>");
        builder.AppendLiteral(Environment.NewLine);

        AppendMonthlyStats(ref builder, totalCount, communityCount, agentCount, botCount, labelTotals.Count, days.Length);

        builder.AppendLiteral("<h2>日別 Pull Request 数</h2>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral(GenerateDailyBarFigure(month, days));

        // Ordered by PR count, then by name so a tie never reorders the chart between builds.
        var ranked = labelTotals
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(MaxPieSliceCount)
            .Select(kv => (kv.Key, labelColors.GetValueOrDefault(kv.Key), kv.Value))
            .ToArray();

        var grandTotal = 0;
        foreach (var (_, count) in labelTotals)
        {
            grandTotal += count;
        }

        var shownTotal = 0;
        foreach (var slice in ranked)
        {
            shownTotal += slice.Item3;
        }

        // The monthly page sits at outputs/yyyy/MM/index.html, the same depth as the daily pages.
        var pieHtml = GenerateLabelPieFigure(ranked, grandTotal, shownTotal, "../../labels/");
        if (pieHtml.Length > 0)
        {
            builder.AppendLiteral("<h2>ラベル別 Pull Request 数（上位");
            builder.AppendFormatted(ranked.Length);
            builder.AppendLiteral("）</h2>");
            builder.AppendLiteral(Environment.NewLine);
            builder.AppendLiteral(pieHtml);
        }

        builder.AppendLiteral("<h2>各 Pull Request の概要</h2>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("<p>この月にマージされた ");
        builder.AppendFormatted(totalCount);
        builder.AppendLiteral(" 件を新しい日から順に並べています。タイトルをクリックするとその日のページの該当箇所へ移動します。");
        if (botCount > 0)
        {
            builder.AppendLiteral("Bot が作成した ");
            builder.AppendFormatted(botCount);
            builder.AppendLiteral(" 件はタイトルのみにして、各日の最後にまとめています。");
        }
        builder.AppendLiteral("</p>");
        builder.AppendLiteral(Environment.NewLine);

        for (var i = days.Length - 1; i >= 0; i--)
        {
            AppendMonthlyDaySection(ref builder, year, month, days[i].Day, days[i].Result);
        }

        var floatingTocHtml = GenerateMonthlyFloatingTocHtml(month, days);
        var content = builder.ToStringAndClear();

        return GenerateTemplateHtml(
            pageKind: HtmlPageKind.Monthly,
            title: $"{year}年{month}月のダイジェスト",
            subTitle: "dotnet/runtimeにマージされたPull RequestをAIで日本語要約",
            content: content,
            viewScript: GenerateScrollToTopHtml() + GenerateOverviewClampScript() + GenerateTableScrollScript(content),
            floatingTocHtml: floatingTocHtml,
            floatingTocScript: GenerateFloatingTocScript());
    }

    private static void AppendMonthlyStats(
        ref DefaultInterpolatedStringHandler builder,
        int totalCount,
        int communityCount,
        int agentCount,
        int botCount,
        int labelCount,
        int dayCount)
    {
        builder.AppendLiteral($$"""
        <div class="stats-grid">
            <div class="stat-card">
                <div class="stat-value">{{totalCount}}</div>
                <div class="stat-label">PR 数（Total）</div>
            </div>
            <div class="stat-card">
                <div class="stat-value">{{communityCount}}</div>
                <div class="stat-label">PR 数（Community）</div>
            </div>
            <div class="stat-card">
                <div class="stat-value">{{agentCount}}</div>
                <div class="stat-label">PR 数（AI Agent）</div>
            </div>
            <div class="stat-card">
                <div class="stat-value">{{botCount}}</div>
                <div class="stat-label">PR 数（Bot）</div>
            </div>
        </div>
        <div class="stats-label-row">
            <div class="stat-card stat-card-label">
                <div class="stat-value">{{labelCount}}</div>
                <div class="stat-label">ラベルタイプ数</div>
            </div>
            <div class="stat-card stat-card-label">
                <div class="stat-value">{{dayCount}}</div>
                <div class="stat-label">更新日数</div>
            </div>
        </div>
        """);
        builder.AppendLiteral(Environment.NewLine);
    }

    private static string GenerateDailyBarFigure(string month, ReadOnlySpan<(string Day, PullRequestAnalyzer.AnalysisResults Result)> days)
    {
        const double BarWidth = 34d;
        const double BarGap = 8d;
        const double ChartHeight = 200d;
        const double LabelHeight = 34d;

        if (days.IsEmpty)
        {
            return string.Empty;
        }

        var maxCount = 0;
        foreach (var (_, result) in days)
        {
            maxCount = Math.Max(maxCount, result.PullRequestTotalCount);
        }
        if (maxCount == 0)
        {
            return string.Empty;
        }

        var width = days.Length * (BarWidth + BarGap);

        // Path coordinates go through the invariant culture: a comma decimal separator would silently break every bar.
        var builder = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        builder.AppendLiteral("<figure class=\"month-bar-figure\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <div class=\"month-bar-body\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("    <svg class=\"month-bar\" viewBox=\"0 0 ");
        builder.AppendFormatted(width, "0.##");
        builder.AppendLiteral(" ");
        builder.AppendFormatted(ChartHeight + LabelHeight, "0.##");
        builder.AppendLiteral("\" width=\"");
        builder.AppendFormatted(width, "0.##");
        builder.AppendLiteral("\" height=\"");
        builder.AppendFormatted(ChartHeight + LabelHeight, "0.##");
        builder.AppendLiteral("\" role=\"img\" aria-label=\"日別の Pull Request 数\">");
        builder.AppendLiteral(Environment.NewLine);

        for (var i = 0; i < days.Length; i++)
        {
            var (day, result) = days[i];
            var count = result.PullRequestTotalCount;
            var barHeight = Math.Max(2d, count / (double)maxCount * ChartHeight);
            var x = i * (BarWidth + BarGap);
            var centerX = x + (BarWidth / 2d);

            builder.AppendLiteral("      <a href=\"#day-");
            builder.AppendLiteral(day);
            builder.AppendLiteral("\"><rect x=\"");
            builder.AppendFormatted(x, "0.##");
            builder.AppendLiteral("\" y=\"");
            builder.AppendFormatted(ChartHeight - barHeight, "0.##");
            builder.AppendLiteral("\" width=\"");
            builder.AppendFormatted(BarWidth, "0.##");
            builder.AppendLiteral("\" height=\"");
            builder.AppendFormatted(barHeight, "0.##");
            builder.AppendLiteral("\" rx=\"3\"><title>");
            builder.AppendLiteral(month);
            builder.AppendLiteral("月");
            builder.AppendLiteral(day);
            builder.AppendLiteral("日 — ");
            builder.AppendFormatted(count);
            builder.AppendLiteral(" PRs</title></rect><text class=\"month-bar-value\" x=\"");
            builder.AppendFormatted(centerX, "0.##");
            builder.AppendLiteral("\" y=\"");
            builder.AppendFormatted(Math.Max(11d, ChartHeight - barHeight - 5d), "0.##");
            builder.AppendLiteral("\">");
            builder.AppendFormatted(count);
            builder.AppendLiteral("</text><text class=\"month-bar-day\" x=\"");
            builder.AppendFormatted(centerX, "0.##");
            builder.AppendLiteral("\" y=\"");
            builder.AppendFormatted(ChartHeight + 16d, "0.##");
            builder.AppendLiteral("\">");
            builder.AppendLiteral(day);
            builder.AppendLiteral("</text></a>");
            builder.AppendLiteral(Environment.NewLine);
        }

        builder.AppendLiteral("    </svg>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  </div>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <figcaption>日付をクリックするとその日のセクションへ移動します。</figcaption>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</figure>");
        builder.AppendLiteral(Environment.NewLine);

        return builder.ToStringAndClear();
    }

    private static void AppendMonthlyDaySection(
        ref DefaultInterpolatedStringHandler builder,
        string year,
        string month,
        string day,
        PullRequestAnalyzer.AnalysisResults result)
    {
        var all = result.AllPullRequestMetadataSpan;
        var botTotal = 0;
        foreach (var metadata in all)
        {
            if (metadata.IsBot) botTotal++;
        }

        builder.AppendLiteral("<h2 id=\"day-");
        builder.AppendLiteral(day);
        builder.AppendLiteral("\" class=\"month-day-head\">");
        builder.AppendLiteral(year);
        builder.AppendLiteral("年");
        builder.AppendLiteral(month);
        builder.AppendLiteral("月");
        builder.AppendLiteral(day);
        builder.AppendLiteral("日 <span class=\"label-pr-count\">(");
        builder.AppendFormatted(all.Length);
        builder.AppendLiteral(" PRs)</span>");
        if (botTotal > 0)
        {
            builder.AppendLiteral("<span class=\"month-day-note\">うち Bot ");
            builder.AppendFormatted(botTotal);
            builder.AppendLiteral(" 件</span>");
        }
        builder.AppendLiteral(" <a class=\"month-day-link\" href=\"./");
        builder.AppendLiteral(day);
        builder.AppendLiteral(".html\">この日のページ →</a></h2>");
        builder.AppendLiteral(Environment.NewLine);

        // Community and AI Agent PRs keep the archive's order; bot PRs are collected below them.
        foreach (var metadata in all)
        {
            if (metadata.IsBot) continue;
            AppendMonthlyPullRequestCard(ref builder, day, metadata, result);
        }

        if (botTotal == 0)
            return;

        builder.AppendLiteral("<div class=\"month-bot-group\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <h3 class=\"month-bot-head\">Bot PRs <span class=\"label-pr-count\">(");
        builder.AppendFormatted(botTotal);
        builder.AppendLiteral(" PRs)</span></h3>");
        builder.AppendLiteral(Environment.NewLine);

        foreach (var metadata in all)
        {
            if (!metadata.IsBot) continue;
            AppendMonthlyBotRow(ref builder, day, metadata);
        }

        builder.AppendLiteral("</div>");
        builder.AppendLiteral(Environment.NewLine);
    }

    private static void AppendMonthlyPullRequestCard(
        ref DefaultInterpolatedStringHandler builder,
        string day,
        PullRequestAnalyzer.Metadata metadata,
        PullRequestAnalyzer.AnalysisResults result)
    {
        var textEncoder = TextEncoder;
        builder.AppendLiteral("<article class=\"month-pr\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <h4 class=\"month-pr-title\"><a href=\"./");
        builder.AppendLiteral(day);
        builder.AppendLiteral(".html#");
        builder.AppendLiteral(metadata.PullRequestNumber);
        builder.AppendLiteral("\">");
        builder.AppendLiteral(textEncoder.Encode(metadata.TitleText));
        builder.AppendLiteral("</a></h4>");
        builder.AppendLiteral(Environment.NewLine);

        builder.AppendLiteral("  <p class=\"month-pr-meta\">");
        if (metadata.Author.Length > 0)
        {
            builder.AppendLiteral("<a href=\"");
            builder.AppendLiteral(metadata.AuthorUrl.Length > 0
                ? textEncoder.Encode(metadata.AuthorUrl)
                : $"https://github.com/{textEncoder.Encode(metadata.Author)}");
            builder.AppendLiteral("\">@");
            builder.AppendLiteral(textEncoder.Encode(metadata.Author));
            builder.AppendLiteral("</a><span class=\"month-pr-sep\">・</span>");
        }
        builder.AppendLiteral("<a href=\"https://github.com/");
        builder.AppendLiteral(Constants.FullRepository);
        builder.AppendLiteral("/pull/");
        builder.AppendLiteral(metadata.PullRequestNumber);
        builder.AppendLiteral("\">GitHub</a>");

        if (metadata.Labels.Length > 0)
        {
            builder.AppendLiteral("<span class=\"month-pr-sep\">・</span>");
        }

        foreach (var label in metadata.Labels)
        {
            builder.AppendLiteral("<a style=\"text-decoration:none;\" href=\"../../labels/");
            builder.AppendLiteral(SanitizeLabelForPath(label));
            builder.AppendLiteral("/index.html\"><span");
            AppendIndexBadgeStyle(ref builder, result.LabelColorGroups.GetValueOrDefault(label));
            builder.AppendLiteral(">");
            builder.AppendLiteral(textEncoder.Encode(label));
            builder.AppendLiteral("</span></a>");
        }
        builder.AppendLiteral("</p>");
        builder.AppendLiteral(Environment.NewLine);

        if (!result.SummaryMap.TryGetValue(metadata.PullRequestNumber, out var summary) || summary.OverviewHtml.Length == 0)
        {
            builder.AppendLiteral("</article>");
            builder.AppendLiteral(Environment.NewLine);
            return;
        }

        var clamped = summary.Overview.Length > OverviewClampChars || summary.HasMoreBlocks;
        builder.AppendLiteral(clamped ? "  <div class=\"month-pr-overview clamped\">" : "  <div class=\"month-pr-overview\">");
        builder.AppendLiteral(summary.OverviewHtml);
        builder.AppendLiteral("</div>");
        builder.AppendLiteral(Environment.NewLine);

        if (clamped)
        {
            builder.AppendLiteral("  <button class=\"month-pr-more\" type=\"button\">続きを読む</button>");
            builder.AppendLiteral(Environment.NewLine);
        }

        builder.AppendLiteral("</article>");
        builder.AppendLiteral(Environment.NewLine);
    }

    private static void AppendMonthlyBotRow(ref DefaultInterpolatedStringHandler builder, string day, PullRequestAnalyzer.Metadata metadata)
    {
        builder.AppendLiteral("  <div class=\"month-pr-bot\"><a href=\"./");
        builder.AppendLiteral(day);
        builder.AppendLiteral(".html#");
        builder.AppendLiteral(metadata.PullRequestNumber);
        builder.AppendLiteral("\">");
        builder.AppendLiteral(TextEncoder.Encode(metadata.TitleText));
        builder.AppendLiteral("</a>");
        if (metadata.Author.Length > 0)
        {
            builder.AppendLiteral("<span class=\"month-pr-botname\">@");
            builder.AppendLiteral(TextEncoder.Encode(metadata.Author));
            builder.AppendLiteral("</span>");
        }
        builder.AppendLiteral("</div>");
        builder.AppendLiteral(Environment.NewLine);
    }

    private static string GenerateMonthlyFloatingTocHtml(string month, ReadOnlySpan<(string Day, PullRequestAnalyzer.AnalysisResults Result)> days)
    {
        if (days.IsEmpty)
        {
            return string.Empty;
        }

        var builder = new DefaultInterpolatedStringHandler(0, 0);
        builder.AppendLiteral("<div id=\"floating-toc\" class=\"floating-toc\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <div class=\"floating-toc-header\">目次</div>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  <nav class=\"floating-toc-nav\">");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("    <ol>");
        builder.AppendLiteral(Environment.NewLine);

        for (var i = days.Length - 1; i >= 0; i--)
        {
            var (day, result) = days[i];
            builder.AppendLiteral("      <li><a href=\"#day-");
            builder.AppendLiteral(day);
            builder.AppendLiteral("\">");
            builder.AppendLiteral(month);
            builder.AppendLiteral("月");
            builder.AppendLiteral(day);
            builder.AppendLiteral("日 (");
            builder.AppendFormatted(result.PullRequestTotalCount);
            builder.AppendLiteral(")</a></li>");
            builder.AppendLiteral(Environment.NewLine);
        }

        builder.AppendLiteral("    </ol>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("  </nav>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("</div>");
        builder.AppendLiteral(Environment.NewLine);
        builder.AppendLiteral("<div id=\"toc-backdrop\" class=\"toc-backdrop\"></div>");
        builder.AppendLiteral(Environment.NewLine);

        return builder.ToStringAndClear();
    }

    // Expands one clamped overview in place. Delegated so 500+ cards cost a single listener.
    private static string GenerateOverviewClampScript()
    {
        return """
<script>
document.addEventListener('click', function(e) {
  var btn = e.target.closest('.month-pr-more');
  if (!btn) return;
  var body = btn.parentElement.querySelector('.month-pr-overview');
  if (!body) return;
  btn.textContent = body.classList.toggle('clamped') ? '続きを読む' : '閉じる';
});
</script>
""";
    }

    // Markdown tables sit in <div class="table-scroll"> (ScrollableTableExtension). Only a page that
    // has one gets the script.
    private static string GenerateTableScrollScript(string contentHtml)
    {
        if (!contentHtml.Contains(ScrollableTableExtension.OpeningTag, StringComparison.Ordinal))
            return "";

        return """
<script>
(function() {
  var boxes = document.querySelectorAll('.table-scroll');
  if (!boxes.length) return;

  function prOf(heading) {
    var text = heading.textContent.trim();
    var match = /^#\d+/.exec(text);
    return match ? match[0] : text;
  }

  var found = [], perBase = new Map(), pr = null, section = null;
  document.querySelectorAll('h2, h3, h4, .table-scroll').forEach(function(el) {
    if (el.tagName === 'H2') { pr = null; section = null; return; }
    if (el.tagName === 'H3') { pr = el; section = null; return; }
    if (el.tagName === 'H4') { section = el; return; }
    var card = el.closest('.month-pr');
    var title = card && card.querySelector('.month-pr-title');
    var parts = title ? [prOf(title)] : [pr && prOf(pr), section && section.textContent.trim()];
    var base = parts.filter(Boolean).join(' ');
    found.push([el, base]);
    perBase.set(base, (perBase.get(base) || 0) + 1);
  });
  var names = new Map(), seen = new Map();
  found.forEach(function(item) {
    var base = item[1], n = (seen.get(base) || 0) + 1;
    seen.set(base, n);
    names.set(item[0], (base ? base + 'の' : '') + '表' + (perBase.get(base) > 1 ? n : '') + '（横にスクロールできます）');
  });

  var hints = new Map();
  function update(box) {
    var scrollable = box.scrollWidth - box.clientWidth > 1;
    if (scrollable === hints.has(box)) return;
    box.classList.toggle('is-scrollable', scrollable);
    if (scrollable) {
      box.tabIndex = 0;
      box.setAttribute('role', 'region');
      box.setAttribute('aria-label', names.get(box));

      var hint = document.createElement('div');
      hint.className = 'table-scroll-hint';
      hint.setAttribute('aria-hidden', 'true');
      hint.textContent = '表は横にスクロールできます';
      box.parentNode.insertBefore(hint, box.nextSibling);
      hints.set(box, hint);
    } else {
      box.removeAttribute('tabindex');
      box.removeAttribute('role');
      box.removeAttribute('aria-label');
      hints.get(box).remove();
      hints.delete(box);
    }
  }

  boxes.forEach(update);
  if (!('ResizeObserver' in window)) return;

  var pending = new Set(), frame = 0;
  var observer = new ResizeObserver(function(entries) {
    entries.forEach(function(entry) { pending.add(entry.target.closest('.table-scroll')); });
    if (frame) return;
    frame = requestAnimationFrame(function() {
      frame = 0;
      pending.forEach(update);
      pending.clear();
    });
  });
  boxes.forEach(function(box) {
    observer.observe(box);
    if (box.firstElementChild) observer.observe(box.firstElementChild);
  });
})();
</script>
""";
    }

    public static string SanitizeLabelForPath(string label)
    {
        // Replace every character outside [A-Za-z0-9._-] with '-' so the label is safe as both a
        // directory name and a URL segment (e.g. "Priority:2" -> "Priority-2"). The same result is
        // used for the on-disk folder and for the link to it, keeping path and href in sync.
        if (label.AsSpan().IndexOfAnyExcept(AllowedLabelPathChars) < 0)
            return label;

        return string.Create(label.Length, label, static (span, state) =>
        {
            for (var i = 0; i < state.Length; i++)
            {
                var c = state[i];
                span[i] = char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-';
            }
        });
    }

    private static void AppendIndexBadgeStyle(ref DefaultInterpolatedStringHandler builder, string? color)
    {
        if (string.IsNullOrEmpty(color))
            return;

        builder.AppendLiteral(" style=\"background-color: ");
        builder.AppendLiteral(color);
        builder.AppendLiteral("; color: ");
        builder.AppendLiteral(GitHubLabalColor.GetFontColor(color));
        builder.AppendLiteral("; display: inline-block; padding: 0 7px; font-size: 12px; font-weight: 500; line-height: 1.5; border-radius: 0.2em; border: 1px solid transparent;\"");
    }

    public static string GeneratePrivacyPolicyHtml()
    {
        const string content = """
      <h2>アクセス解析ツールについて</h2>
      <p>当サイトでは、Googleによるアクセス解析ツール「Googleアナリティクス」を使用しています。このGoogleアナリティクスはデータの収集のためにCookieを使用しています。このデータは匿名で収集されており、個人を特定するものではありません。</p>
      <p>この機能はCookieを無効にすることで収集を拒否することが出来ますので、お使いのブラウザの設定をご確認ください。この規約に関しての詳細は<a href="https://marketingplatform.google.com/about/analytics/terms/jp/">Googleアナリティクスサービス利用規約</a>のページや<a href="https://policies.google.com/technologies/partner-sites?hl=ja">Google のサービスを使用するサイトやアプリから収集した情報の Google による使用</a>ページをご覧ください。</p>
""";

        return GenerateTemplateHtml(
            pageKind: HtmlPageKind.Privacy,
            title: "プライバシーポリシー",
            subTitle: "dotnet/runtimeにマージされたPull RequestをAIで日本語要約",
            content: content,
            viewScript: "",
            floatingTocHtml: "",
            floatingTocScript: "");
    }

    private static string GenerateLabelPage(HtmlPageKind pageKind, string title, string content, string bodyEndHtml = "")
    {
        return GenerateTemplateHtml(
            pageKind: pageKind,
            title: title,
            subTitle: "dotnet/runtimeにマージされたPull RequestをAIで日本語要約",
            content: content,
            viewScript: bodyEndHtml,
            floatingTocHtml: "",
            floatingTocScript: "");
    }

    private static string GenerateTemplateHtml(HtmlPageKind pageKind, string title, string subTitle, string content, string viewScript, string floatingTocHtml, string floatingTocScript)
    {
        return $$"""
<!DOCTYPE html>
<html lang="ja">
<head>
  <!-- Google tag (gtag.js) -->
  <script async src="https://www.googletagmanager.com/gtag/js?id=G-34XNJ13EZY"></script>
  <script>
    window.dataLayer = window.dataLayer || [];
    function gtag(){dataLayer.push(arguments);}
    gtag('js', new Date());
  
    gtag('config', 'G-34XNJ13EZY');
  </script>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>{{title}}</title>
  <meta name="description" content="Merged pull request in dotnet/runtime digest." />
  <meta name="author" content="prozolic" />
  <meta name="keywords" content="C#,.NET,pull request,LLM," />
  <meta name="robots" content="index, follow" />
  <meta name="theme-color" content="#03173d" />

  <!-- Open Graph meta tags -->
  <meta property="og:type" content="website" />
  <meta property="og:url" content="https://prozolic.github.io/PRDigest.NET/" />
  <meta property="og:title" content="{{title}}" />
  <meta property="og:site_name" content="PR Digest.NET" />
  <meta property="og:description" content="Merged pull request in dotnet/runtime digest." />
  <meta property="og:image" content="https://prozolic.github.io/PRDigest.NET/icon-512.png" />
  <meta property="og:locale" content="ja_JP" />

  <meta name="twitter:card" content="summary" />

  <link rel="shortcut icon" href="https://prozolic.github.io/PRDigest.NET/favicon.ico" />
  <link rel="icon" type="image/png" sizes="16x16" href="https://prozolic.github.io/PRDigest.NET/icon-512.png" />
  <link rel="icon" type="image/png" sizes="32x32" href="https://prozolic.github.io/PRDigest.NET/icon-512.png" />
  <link rel="icon" type="image/png" sizes="192x192" href="https://prozolic.github.io/PRDigest.NET/icon-512.png" />
  <link rel="icon" type="image/png" sizes="512x512" href="https://prozolic.github.io/PRDigest.NET/icon-512.png" />
  <link rel="alternate" type="application/rss+xml" title="PR Digest.NET" href="https://prozolic.github.io/PRDigest.NET/feed.xml" />

  <link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&family=JetBrains+Mono:wght@400;500&display=swap" rel="stylesheet">
  <link href="https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/themes/prism.min.css" rel="stylesheet">
  <style>
{{GetCssStyle(pageKind)}}
  </style>
</head>
<body>
  <script src="https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/components/prism-core.min.js"></script>
  <script src="https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/plugins/autoloader/prism-autoloader.min.js"></script>
  <nav class="navbar fixtop"> 
    <div class="container">
      <a class="navbarlink" href="https://prozolic.github.io/PRDigest.NET/">PR Digest.NET</a>
      <div style="display: flex; gap: 8px; align-items: center;">
        <!-- Material Design Icons: rss https://pictogrammers.com/library/mdi/icon/rss/ -->
        <a href="https://prozolic.github.io/PRDigest.NET/feed.xml">
          <svg style="filter: invert(1);" xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24"><path d="M6.18 15.64a2.18 2.18 0 0 1 2.18 2.18C8.36 19.01 7.38 20 6.18 20C4.98 20 4 19.01 4 17.82a2.18 2.18 0 0 1 2.18-2.18M4 4.44A15.56 15.56 0 0 1 19.56 20h-2.83A12.73 12.73 0 0 0 4 7.27V4.44m0 5.66a9.9 9.9 0 0 1 9.9 9.9h-2.83A7.07 7.07 0 0 0 4 12.93V10.1z"/></svg>
        </a>
        <!-- GitHub Octicons: mark-github https://github.com/primer/octicons/blob/main/icons/mark-github-24.svg -->
        <a href="https://github.com/prozolic/PRDigest.NET">
          <svg style="filter: invert(1);" xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24"><path d="M12.5.75C6.146.75 1 5.896 1 12.25c0 5.089 3.292 9.387 7.863 10.91.575.101.79-.244.79-.546 0-.273-.014-1.178-.014-2.142-2.889.532-3.636-.704-3.866-1.35-.13-.331-.69-1.352-1.18-1.625-.402-.216-.977-.748-.014-.762.906-.014 1.553.834 1.769 1.179 1.035 1.74 2.688 1.25 3.349.948.1-.747.402-1.25.733-1.538-2.559-.287-5.232-1.279-5.232-5.678 0-1.25.445-2.285 1.178-3.09-.115-.288-.517-1.467.115-3.048 0 0 .963-.302 3.163 1.179.92-.259 1.897-.388 2.875-.388.977 0 1.955.13 2.875.388 2.2-1.495 3.162-1.179 3.162-1.179.633 1.581.23 2.76.115 3.048.733.805 1.179 1.825 1.179 3.09 0 4.413-2.688 5.39-5.247 5.678.417.36.776 1.05.776 2.128 0 1.538-.014 2.774-.014 3.162 0 .302.216.662.79.547C20.709 21.637 24 17.324 24 12.25 24 5.896 18.854.75 12.5.75Z"></path></svg>
        </a>
      </div>
    </div>
  </nav>
  <header class="head">
    <div class="container">
      <div style="text-align: center; width: 100%;">
        <h1 style="margin: 0 0 8px 0; padding: 0; border: none; color: #ffffff; font-size: 36px;">{{title}}</h1>
        <p style="margin: 0; color: #9ca3af; font-size: 16px;">{{subTitle}}</p>
      </div>
    </div>
  </header>
<div class="page">
  <main class="main">
    <div class="content">
      {{content}}
    </div>
  </main>
</div>
<footer>
  <div>
    <p><a href="{{GetSiteRootPath(pageKind)}}privacy.html">プライバシーポリシー</a></p>
    <p>Copyright &copy; 2025 prozolic</p>
  </div>
</footer>
{{viewScript}}
{{floatingTocHtml}}
{{floatingTocScript}}
</body>
</html>
""";

    }

    private static string GenerateViewScript()
    {
        return """
<button id="scroll-to-top" class="scroll-to-top" type="button" aria-label="ページ上部へ戻る" title="ページ上部へ戻る">
  <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24" aria-hidden="true"><path fill="currentColor" d="M13,20H11V8L5.5,13.5L4.08,12.08L12,4.16L19.92,12.08L18.5,13.5L13,8V20Z"/></svg>
</button>
<script>
document.addEventListener('DOMContentLoaded', function() {
  var tabs = document.querySelectorAll('.view-tab');
  var panels = document.querySelectorAll('.view-panel');
  tabs.forEach(function(tab) {
    tab.addEventListener('click', function() {
      var view = this.getAttribute('data-view');
      tabs.forEach(function(t) { t.classList.remove('active'); });
      this.classList.add('active');
      panels.forEach(function(p) { p.style.display = 'none'; });
      document.getElementById(view + '-view').style.display = '';
    });
  });

  var btn = document.getElementById('scroll-to-top');
  if (!btn) return;
  function toggle() {
    if (window.scrollY > 300) { btn.classList.add('visible'); }
    else { btn.classList.remove('visible'); }
  }
  toggle();
  window.addEventListener('scroll', toggle, { passive: true });
  btn.addEventListener('click', function() {
    window.scrollTo({ top: 0, behavior: 'smooth' });
  });
});
</script>
""";
    }

    private static string GenerateScrollToTopHtml()
    {
        return """
<button id="scroll-to-top" class="scroll-to-top" type="button" aria-label="ページ上部へ戻る" title="ページ上部へ戻る">
  <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24" aria-hidden="true"><path fill="currentColor" d="M13,20H11V8L5.5,13.5L4.08,12.08L12,4.16L19.92,12.08L18.5,13.5L13,8V20Z"/></svg>
</button>
<script>
document.addEventListener('DOMContentLoaded', function() {
  var btn = document.getElementById('scroll-to-top');
  if (!btn) return;
  function toggle() {
    if (window.scrollY > 300) { btn.classList.add('visible'); }
    else { btn.classList.remove('visible'); }
  }
  toggle();
  window.addEventListener('scroll', toggle, { passive: true });
  btn.addEventListener('click', function() {
    window.scrollTo({ top: 0, behavior: 'smooth' });
  });
});
</script>
""";
    }

    private static string GenerateFloatingTocScript()
    {
        return """
<script>
document.addEventListener('DOMContentLoaded', function() {
  var toc = document.getElementById('floating-toc');
  var backdrop = document.getElementById('toc-backdrop');
  if (!toc) return;

  function alignTocToContent() {
    var content = document.querySelector('.content');
    if (!content) return;

    var rect = content.getBoundingClientRect();

    // Sync top with .content's visible top, clamped to stay inside viewport
    var top = Math.max(0, rect.top);
    toc.style.top = top + 'px';

    // Constrain maxHeight so the TOC does not overlap the footer
    var footer = document.querySelector('footer');
    var footerRect = footer.getBoundingClientRect();
    var gap = footerRect.top - rect.bottom;
    var bottomBound = footer ? Math.min(window.innerHeight, footerRect.top - gap) : window.innerHeight;
    toc.style.maxHeight = Math.max(100, bottomBound - top) + 'px';

    // Left edge: only on wide screens where the sidebar is shown
    if (window.innerWidth >= 1600) {
      toc.style.left = (rect.right + 8) + 'px';
      toc.style.right = 'auto';
    } else {
      toc.style.left = '';
      toc.style.right = '';
    }
  }

  alignTocToContent();
  window.addEventListener('resize', alignTocToContent);
  window.addEventListener('scroll', alignTocToContent, { passive: true });

  // --- Active heading tracking (Zenn-style) ---
  var headings = Array.from(document.querySelectorAll('h2[id], h3[id]'));
  var tocLinks = Array.from(toc.querySelectorAll('a[href^="#"]'));
  var visibilityMap = new Map();

  function setActiveLink(id) {
    tocLinks.forEach(function(a) {
      var isActive = a.getAttribute('href') === '#' + id;
      a.classList.toggle('toc-active', isActive);
      if (isActive) {
        // Auto-scroll the TOC nav so the active item stays visible
        var nav = toc.querySelector('.floating-toc-nav');
        if (nav) {
          var aTop = a.offsetTop;
          var navHeight = nav.clientHeight;
          if (aTop < nav.scrollTop || aTop > nav.scrollTop + navHeight - 32) {
            nav.scrollTop = aTop - navHeight / 2;
          }
        }
      }
    });
  }

  var observer = new IntersectionObserver(function(entries) {
    entries.forEach(function(entry) {
      visibilityMap.set(entry.target.id, entry.isIntersecting);
    });

    // First visible heading in document order
    var activeId = null;
    for (var i = 0; i < headings.length; i++) {
      if (visibilityMap.get(headings[i].id)) {
        activeId = headings[i].id;
        break;
      }
    }

    // If none visible, use last heading above viewport
    if (!activeId) {
      for (var i = headings.length - 1; i >= 0; i--) {
        if (headings[i].getBoundingClientRect().top < 0) {
          activeId = headings[i].id;
          break;
        }
      }
    }

    if (activeId) setActiveLink(activeId);
  }, { rootMargin: '0px 0px -80% 0px' });

  headings.forEach(function(h) { observer.observe(h); });
  // --- End active heading tracking ---

  function closeToc() {
    toc.classList.remove('open');
    backdrop.classList.remove('visible');
  }

  backdrop.addEventListener('click', closeToc);

  tocLinks.forEach(function(a) {
    a.addEventListener('click', closeToc);
  });
});
</script>
""";
    }

    private static string GetCssStyle(HtmlPageKind pageKind) => pageKind switch
    {
        HtmlPageKind.Index => IndexCss,
        HtmlPageKind.Daily => DailyCss,
        HtmlPageKind.Monthly => MonthlyCss,
        HtmlPageKind.LabelIndex => LabelIndexCss,
        HtmlPageKind.LabelPage => LabelPageCss,
        HtmlPageKind.Privacy => PrivacyCss,
        _ => BaseCss,
    };

    private static string GetSiteRootPath(HtmlPageKind pageKind) => pageKind switch
    {
        HtmlPageKind.Index or HtmlPageKind.Privacy => "",
        HtmlPageKind.LabelIndex => "../",
        HtmlPageKind.Daily or HtmlPageKind.Monthly or HtmlPageKind.LabelPage => "../../",
        _ => throw new ArgumentOutOfRangeException(nameof(pageKind)),
    };

    // outputs/index.html: month <details> list, latest digest stats, scroll-to-top button.
    private const string IndexCss = BaseCss + DetailsCss + DayListCss + MonthLinkCss + StatsCss + ScrollToTopCss;

    // outputs/yyyy/MM/dd.html: markdown body (code/table/strong), view tabs, label groups, floating TOC.
    private const string DailyCss =
        BaseCss + DayBreadcrumbCss + DetailsCss + MarkdownContentCss + TableCss + DailyTableScrollCss +
        TableOfContentsCss + ViewTabsCss + LabelGroupCss + LabelPrCountCss + LabelPrListCss + LabelPieCss +
        FloatingTocCss + ScrollToTopCss;

    // "ホーム › yyyy年MM月 › dd日" at the top of a daily page. The links look like a small line of
    // text but get a 44px-tall hit area so they are easy to tap on a phone.
    private const string DayBreadcrumbCss = """
    .day-breadcrumb {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      column-gap: 4px;
      margin: -12px 0 12px 0;
      font-size: 14px;
      color: #6b7280;
    }

    .day-breadcrumb a {
      display: inline-flex;
      align-items: center;
      min-height: 44px;
      padding: 0 6px;
      margin: 0 -6px;
      text-decoration: none;
    }

    .day-breadcrumb a:hover {
      text-decoration: underline;
    }

    .day-breadcrumb-sep {
      color: #9ca3af;
    }

    @media (prefers-color-scheme: dark) {
      .day-breadcrumb {
        color: #9ca3af;
      }

      .day-breadcrumb-sep {
        color: #6b7280;
      }
    }


""";

    // outputs/yyyy/MM/index.html: month stats, daily bars, label pie, and every PR with its overview.
    private const string MonthlyCss =
        BaseCss + MarkdownContentCss + StatsCss + LabelPrCountCss + LabelPieCss +
        MonthlyPrCss + FloatingTocCss + ScrollToTopCss;

    // outputs/labels/index.html: sortable label table only (no <details>, no scroll-to-top button).
    private const string LabelIndexCss = BaseCss + TableCss + LabelPrCountCss + LabelIndexTableCss + LabelPieCss;

    // outputs/labels/{label}/index.html: a single PR list plus the scroll-to-top button.
    private const string LabelPageCss = BaseCss + LabelPrListCss + ScrollToTopCss;

    // outputs/privacy.html: headings, paragraphs and lists only.
    private const string PrivacyCss = BaseCss;

    // Layout shared by every page: navbar, header, content card, base typography and footer.
    private const string BaseCss = """
    * {
      box-sizing: border-box;
    }

    :root {
      interpolate-size: allow-keywords;
    }

    body {
      margin: 0;
      padding: 0;
      overflow-x: hidden;
      font-family: 'Inter', -apple-system, BlinkMacSystemFont, "Segoe UI", "Noto Sans JP", "Hiragino Kaku Gothic ProN", Meiryo, sans-serif;
      font-size: 16px;
      font-feature-settings: "palt" 1;
      line-height: 1.8;
      letter-spacing: 0.05em;
      color: #333;
      background-color: #f9fafb;
    }

    .navbar {
      position: absolute;
      background: #151b23;
      display: flex;
      align-items: center;
      width: 100%;
      height: 60px;
      padding: 0;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.1);
    }

    .fixtop {
      top: 0;
      right: 0;
      left: 0;
      z-index: 1030;
    }

    .head {
      background: #151b23;
      padding-top: 60px;
      padding-bottom: 40px;
      margin-bottom: 0;
    }

    .container {
      display: flex;
      justify-content: space-between;
      align-items: center;
      width: 100%;
      margin: 0 auto;
      padding: 0 24px;
    }

    .page {
      min-height: 100vh;
      padding: 24px 16px;
    }

    .main {
      margin: 0 auto;
    }

    .content {
      background: #ffffff;
      width: 100%;
      padding: 48px 40px;
      border-radius: 8px;
      box-shadow: 0 2px 8px rgba(0, 0, 0, 0.04);
    }

    h1 {
      font-size: 32px;
      font-weight: 700;
      line-height: 1.4;
      margin: 0 0 32px 0;
      padding-bottom: 16px;
      color: #1a1a1a;
    }

    h2 {
      font-size: 24px;
      font-weight: 700;
      line-height: 1.5;
      margin: 48px 0 24px 0;
      color: #1a1a1a;
      padding-top: 16px;
      border-top: 1px solid #e5e7eb;
    }

    h2:first-of-type {
      margin-top: 0;
      padding-top: 0;
      border-top: none;
    }

    h3 {
      font-size: 20px;
      font-weight: 600;
      font-weight: bold;
      line-height: 1.5;
      margin: 32px 0 16px 0;
      overflow-wrap: break-word;
      color: #1a1a1a;
    }

    p {
      margin: 16px 0;
      overflow-wrap: break-word;
      color: #374151;
    }

    a {
      color: #2563eb;
      border-radius: 24px;
      line-height: 24px;
      text-decoration: none;
    }

    a:hover {
      color: #2563eb;
      text-decoration: underline;
    }

    .navbarlink {
      color: white;
      border-radius: 24px;
      line-height: 24px;
      font-size: 16px;
      text-decoration: none;
    }

    .navbarlink:hover {
      color: #9ca3af;
      text-decoration: none;
    }

    ul {
      margin: 0;
      padding: 2px 2px;
      padding-left: 24px;
    }

    ul p{
      margin: 0;
      padding: 0;
    }

    li {
      margin: 0;
      padding: 2px 2px;
      color: #374151;
    }

    footer {
      background: #151b23;
      color: #9ca3af;
      padding: 32px 24px;
      margin-top: 48px;
      text-align: center;
      font-size: 14px;
    }

    footer p {
      margin: 8px 0;
      color: #9ca3af;
    }

    /* The footer stays dark in light mode too, so links get a light color (the body link blue is
       too dark here) and a 44px-tall hit area for phones. */
    footer a {
      display: inline-flex;
      align-items: center;
      min-height: 44px;
      padding: 0 6px;
      color: #d1d5db;
      text-decoration: underline;
    }

    footer a:hover {
      color: #ffffff;
    }

    @media (min-width: 1200px) {
      .container {
        max-width: 1140px;
      }

      .content {
        max-width: 1140px;
      }

      .main {
        max-width: 1140px;
      }

    }

    @media (max-width: 768px) {
      .page {
        padding: 16px 8px;
      }

      .container {
        max-width: 720px;
      }


      .main {
        max-width: 720px;
      }

      .content {
        max-width: 720px;
        padding: 32px 24px;
      }

      h1 {
        font-size: 28px;
      }

      h2 {
        font-size: 22px;
      }

      h3 {
        font-size: 18px;
      }

      body {
        font-size: 15px;
      }

      li {
        word-break: break-word;
        overflow-wrap: anywhere;
      }

    }

    @media (prefers-color-scheme: dark) {
      body {
        background-color: #111827;
        color: #e5e7eb;
      }

      .content {
        background: #1f2937;
        box-shadow: 0 2px 8px rgba(0, 0, 0, 0.2);
      }

      h1, h2, h3 {
        color: #f9fafb;
      }

      h1 {
        border-bottom-color: #374151;
      }

      h2 {
        border-top-color: #374151;
      }

      p, li {
        color: #d1d5db;
      }

      a {
        color: #60a5fa;
      }

      a:hover {
        color: #93c5fd;
      }
    }


""";

    // <details>/<summary> blocks: the month list on index.html and the label groups on daily pages.
    private const string DetailsCss = """
    details {
      margin: 0px 0px 8px 0px;
      background-color: #f5f5f5;
    }

    details::details-content {
      height: 0;
      overflow: clip;
      opacity: 0;
      transition: height 0.1s ease, opacity 0.1s ease,
        content-visibility 0.1s ease allow-discrete;
    }

    details[open]::details-content {
      height: auto; /* for unsupported browser */
      height: calc-size(auto, size);
      opacity: 1;
    }

    summary {
      background-color: #ddd;
      padding: 1em 1em;
      border-radius: 4px;
      font-weight: bold;
      cursor: pointer;
    }

    @media (max-width: 768px) {
      summary {
        padding: 1.2em 1em;
        font-size: 16px;
      }
    }

    @media (prefers-color-scheme: dark) {
      details {
        background-color: #1f2937;
      }

      summary {
        background-color: #374151;
      }
    }


""";

    // Day links on index.html, laid out as a multi-column grid.
    private const string DayListCss = """
    .daylist {
      list-style-type: none;
      display: grid;
      grid-auto-flow: column;
      grid-template-rows: repeat(12, auto);
    }

    .dayitem {
      list-style: none;
      display: flex;
      align-items: center;
    }

    @media (max-width: 768px) {
      .daylist {
        list-style-type: none;
        display: grid;
        grid-auto-flow: column;
        grid-template-rows: repeat(16, auto);
      }
    }


""";

    private const string MonthLinkCss = """
    .month-link {
      margin-left: 12px;
      padding: 1px 8px;
      border: 1px solid #c7d2e5;
      border-radius: 2em;
      color: #1f4e8c;
      font-size: 13px;
      font-weight: 500;
      text-decoration: none;
      white-space: nowrap;
    }

    .month-link:hover {
      background: #e8f0fb;
    }

    @media (prefers-color-scheme: dark) {
      .month-link {
        border-color: #33415c;
        color: #9dc2ff;
      }

      .month-link:hover {
        background: #1b2740;
      }
    }


""";

    // PR count cards for the latest digest on index.html.
    private const string StatsCss = """
    .stats-grid {
      display: grid;
      grid-template-columns: repeat(4, minmax(0, 1fr));
      gap: 16px;
      margin: 16px 0 8px 0;
    }

    .stats-label-row {
      display: grid;
      grid-template-columns: repeat(4, minmax(0, 1fr));
      gap: 16px;
      margin: 0 0 24px 0;
    }

    .stat-card {
      background: #f0f6ff;
      border: 1px solid #e5e7eb;
      border-radius: 8px;
      padding: 24px;
      text-align: center;
      min-width: 0;
    }

    .stat-value {
      font-size: 36px;
      font-weight: 700;
      color: #1a1a1a;
      line-height: 1.2;
      font-family: 'JetBrains Mono', 'Consolas', monospace;
    }

    .stat-label {
      font-size: 14px;
      color: #6b7280;
      margin-top: 4px;
      overflow-wrap: break-word;
    }

    @media (max-width: 768px) {
      .stats-grid,
      .stats-label-row {
        grid-template-columns: repeat(2, minmax(0, 1fr));
      }

      .stat-value {
        font-size: 28px;
      }
    }

    @media (prefers-color-scheme: dark) {
      .stat-card {
        background: #374151;
        border-color: #4b5563;
      }

      .stat-value {
        color: #f9fafb;
      }

      .stat-label {
        color: #9ca3af;
      }
    }


""";

    // Inline code, code blocks, emphasis, label badges and the table scroll box rendered from the
    // summarized markdown (daily pages and the monthly overviews).
    private const string MarkdownContentCss = """
    code {
      font-family: 'JetBrains Mono', 'Consolas', 'Monaco', 'Courier New', monospace;
      font-size: 14px;
      background: #f3f4f6;
      padding: 2px 6px;
      border-radius: 4px;
      color: #e11d48;
    }

    pre {
      margin: 24px 0;
      padding: 0;
      border-radius: 8px;
      overflow: hidden;
      background: #f9fafb;
      border: 1px solid #e5e7eb;
    }

    pre code {
      display: block;
      padding: 16px 20px;
      overflow-x: auto;
      background: transparent;
      color: inherit;
      border-radius: 0;
    }

    strong {
      font-weight: 600;
      color: #1a1a1a;
    }

    .table-scroll {
      overflow-x: auto;
    }

    .table-scroll-hint {
      margin: 4px 0 8px 0;
      font-size: 12px;
      line-height: 1.5;
      color: #6b7280;
    }

    .table-scroll:focus-visible {
      outline: 3px solid #2563eb;
      outline-offset: 2px;
    }

    @media (max-width: 768px) {
      code {
        word-break: break-all;
        overflow-wrap: anywhere;
      }

      pre code {
        word-break: break-all;
        white-space: pre-wrap;
        overflow-wrap: anywhere;
      }

      li > span[style*="border-radius:2em"] {
        white-space: normal !important;
        overflow-wrap: anywhere;
      }
    }

    @media (prefers-color-scheme: dark) {
      strong {
        color: #f9fafb;
      }

      code {
        background: #374151;
        color: #fca5a5;
      }

      pre {
        background: #111827;
        border-color: #374151;
      }

      .table-scroll-hint {
        color: #9ca3af;
      }

      .table-scroll:focus-visible {
        outline-color: #93c5fd;
      }
    }

    @media print {
      .table-scroll {
        overflow: visible;
      }

      .table-scroll-hint {
        display: none;
      }
    }


""";

    // Tables: markdown tables on daily pages and the label table on labels/index.html.
    private const string TableCss = """
    table {
      width: 100%;
      border-collapse: collapse;
      margin: 16px 0;
      font-size: 14px;
      color: #374151;
    }

    th {
      background: #f3f4f6;
      color: #1a1a1a;
      font-weight: 600;
      text-align: left;
      padding: 10px 14px;
      border: 1px solid #e5e7eb;
      overflow-wrap: break-word;
    }

    td {
      padding: 8px 14px;
      border: 1px solid #e5e7eb;
      overflow-wrap: anywhere;
      word-break: break-word;
    }

    @media (prefers-color-scheme: dark) {
      th {
        background: #374151;
        color: #f9fafb;
        border-color: #4b5563;
      }

      td {
        border-color: #4b5563;
        color: #d1d5db;
      }
    }


""";

    // Daily pages only: spacing of the markdown tables in their .table-scroll box.
    private const string DailyTableScrollCss = """
    /* The table's own 16px margin moves to the box, so the scrollbar sits right under the table. */
    .table-scroll {
      margin: 16px 0;
    }

    .table-scroll > table {
      margin: 0;
    }

    /* A scrolling table hands its bottom margin to the hint after it. Screen only: print hides the
       hint, so there the table keeps its own margin. */
    @media screen {
      .table-scroll.is-scrollable {
        margin-bottom: 0;
      }
    }

    .table-scroll-hint {
      margin-bottom: 16px;
    }

    /* Narrower cells let more tables fit a phone before they have to scroll. */
    @media (max-width: 768px) {
      .table-scroll th,
      .table-scroll td {
        padding: 8px 10px;
      }
    }


""";

    // The markdown-generated table of contents on daily pages.
    private const string TableOfContentsCss = """
    #table-of-contents + ol li {
      padding: 0;
      margin: 0;
      font-weight: bold;
    }

    #table-of-contents + ol li a {
      color: #2563eb;
      font-weight: bold;
      text-decoration: underline;
    }

    #table-of-contents + ol li a:hover {
      color: #1d4ed8;
      text-decoration: underline;
    }

    @media (prefers-color-scheme: dark) {
      #table-of-contents + ol li a {
        color: #60a5fa;
      }
    }


""";

    // List / category / label view switcher on daily pages.
    private const string ViewTabsCss = """
    .view-tabs {
      display: flex;
      border-bottom: 2px solid #e5e7eb;
      margin: 24px 0 16px 0;
    }

    .view-tab {
      padding: 10px 24px;
      background: transparent;
      color: #6b7280;
      font-size: 16px;
      font-weight: 600;
      border: none;
      border-bottom: 2px solid transparent;
      margin-bottom: -2px;
      cursor: pointer;
      transition: color 0.15s, border-bottom-color 0.15s;
    }

    .view-tab:hover {
      color: #2563eb;
    }

    .view-tab.active {
      color: #2563eb;
      border-bottom-color: #2563eb;
    }

    @media (max-width: 768px) {
      .view-tab {
        padding: 8px 16px;
        font-size: 14px;
      }
    }

    @media (prefers-color-scheme: dark) {
      .view-tabs {
        border-bottom-color: #374151;
      }

      .view-tab {
        color: #9ca3af;
      }

      .view-tab:hover,
      .view-tab.active {
        color: #60a5fa;
        border-bottom-color: #60a5fa;
      }
    }


""";

    // Collapsible category / label groups on daily pages.
    private const string LabelGroupCss = """
    .label-group {
      margin: 0 0 8px 0;
    }

    .label-group-summary {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px;
    }

    @media (prefers-color-scheme: dark) {
      .label-group {
        background-color: #1f2937;
      }

      .label-group-summary {
        background-color: #374151;
      }
    }


""";

    // "(N PRs)" annotation used by daily pages and the label table.
    private const string LabelPrCountCss = """
    .label-pr-count {
      font-size: 13px;
      color: #6b7280;
      font-weight: normal;
    }

    @media (prefers-color-scheme: dark) {
      .label-pr-count {
        color: #9ca3af;
      }
    }


""";

    // PR link lists inside label groups and on label pages.
    private const string LabelPrListCss = """
    .label-pr-list {
      padding: 8px 16px 8px 32px;
    }

    .label-pr-list li {
      padding: 2px 0;
    }

    .label-pr-list li a {
      color: #2563eb;
      text-decoration: underline;
    }

    .label-pr-list li a:hover {
      color: #1d4ed8;
    }

    @media (max-width: 768px) {
      .label-pr-list {
        padding: 8px 8px 8px 24px;
      }
    }

    @media (prefers-color-scheme: dark) {
      .label-pr-list li a {
        color: #60a5fa;
      }

      .label-pr-list li a:hover {
        color: #93c5fd;
      }
    }


""";

    // Sidebar table of contents shown on daily pages.
    private const string FloatingTocCss = """
    .floating-toc {
      position: fixed;
      top: 220px;
      right: 12px;
      width: 200px;
      max-height: calc(100vh - 220px);
      overflow-y: auto;
      background: #fff;
      border-radius: 8px;
      padding: 12px;
      z-index: 200;
      display: none;
    }

    .floating-toc-header {
      font-weight: 700;
      font-size: 13px;
      padding-bottom: 8px;
      margin-bottom: 8px;
      border-bottom: 1px solid #e5e7eb;
      color: #1a1a1a;
    }

    .floating-toc-nav ol {
      padding-left: 14px;
      margin: 0;
    }

    .floating-toc-nav ol li {
      font-weight: normal;
      padding: 2px 0;
      font-size: 12px;
    }

    .floating-toc-nav ol li {
      border-left: 2px solid transparent;
      padding-left: 6px;
    }

    .floating-toc-nav ol li a {
      display: block;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
      color: #6b7280;
      text-decoration: none;
      line-height: 1.5;
      transition: color 0.15s;
    }

    .floating-toc-nav ol li a:hover {
      color: #2563eb;
      text-decoration: none;
    }

    .floating-toc-nav ol li:has(a.toc-active) {
      border-left-color: #2563eb;
    }

    .floating-toc-nav ol li a.toc-active {
      color: #2563eb;
      font-weight: 700;
    }

    .toc-backdrop {
      position: fixed;
      inset: 0;
      background: rgba(0,0,0,0.35);
      z-index: 190;
      display: none;
    }

    .toc-backdrop.visible { display: block; }

    @media (min-width: 1600px) {
      .floating-toc { display: block; }
    }

    @media (max-width: 1599px) {
      .floating-toc.open {
        display: block;
        top: 0;
        right: 0;
        height: 100vh;
        max-height: 100vh;
        width: min(280px, 85vw);
        border-radius: 0;
        border-top: none;
        border-bottom: none;
        border-right: none;
        padding-top: 24px;
      }
    }

    @media (prefers-color-scheme: dark) {
      .floating-toc {
        background: #1f2937;
        border-color: #374151;
      }

      .floating-toc-header {
        color: #f9fafb;
        border-bottom-color: #374151;
      }

      .floating-toc-nav ol li a { color: #9ca3af; }
      .floating-toc-nav ol li a:hover { color: #60a5fa; }
      .floating-toc-nav ol li a.toc-active { color: #60a5fa; }
      .floating-toc-nav ol li:has(a.toc-active) { border-left-color: #60a5fa; }
    }


""";

    // Floating "back to top" button.
    private const string ScrollToTopCss = """
    .scroll-to-top {
      position: fixed;
      bottom: 24px;
      right: 24px;
      width: 44px;
      height: 44px;
      display: flex;
      align-items: center;
      justify-content: center;
      padding: 0;
      border: none;
      border-radius: 50%;
      background: #2563eb;
      color: #ffffff;
      cursor: pointer;
      box-shadow: 0 2px 8px rgba(0, 0, 0, 0.25);
      opacity: 0;
      visibility: hidden;
      transition: opacity 0.2s ease, visibility 0.2s ease;
      z-index: 300;
    }

    .scroll-to-top.visible {
      opacity: 1;
      visibility: visible;
    }

    .scroll-to-top:hover {
      background: #1d4ed8;
    }

    /* 画面幅が広いときは .content（最大1140px・中央寄せ）の右下に寄せる。本文右端からの余白は通常時と同じ24px */
    @media (min-width: 1200px) {
      .scroll-to-top {
        right: calc((100vw - 1140px) / 2 + 24px);
      }
    }

    @media (max-width: 768px) {
      .scroll-to-top {
        bottom: 16px;
        right: 16px;
      }
    }


""";

    private const string LabelPieCss = """
    .label-pie-figure {
      margin: 0 0 24px 0;
    }

    /* The legend column is sized to its longest row rather than to the card, so the counts sit
       next to the labels instead of being pushed against the right edge. */
    .label-pie-body {
      display: grid;
      grid-template-columns: minmax(180px, 260px) minmax(0, max-content);
      gap: 24px;
      align-items: center;
      justify-content: start;
    }

    .label-pie {
      width: 100%;
      height: auto;
    }

    .label-pie-slice {
      stroke: #ffffff;
      stroke-width: 2;
    }

    .label-pie-number {
      font-size: 13px;
      font-weight: 700;
      text-anchor: middle;
      dominant-baseline: middle;
    }

    .label-pie-total {
      font-size: 28px;
      font-weight: 700;
      text-anchor: middle;
      fill: currentColor;
    }

    .label-pie-total-label {
      font-size: 11px;
      text-anchor: middle;
      fill: currentColor;
      opacity: 0.65;
    }

    /* One grid for the whole legend rather than one per row: the columns line up across rows and
       each is only as wide as its widest cell, so the counts stay next to the labels. The rows
       are laid out by the <ol>, so the <li> elements carry explicit roles in the markup. */
    .label-pie-legend {
      display: grid;
      grid-template-columns: 22px minmax(0, max-content) max-content max-content;
      gap: 8px 16px;
      align-items: center;
      list-style: none;
      margin: 0;
      padding: 0;
      font-size: 14px;
    }

    .label-pie-legend li {
      display: contents;
    }

    .label-pie-no {
      width: 22px;
      height: 22px;
      border-radius: 50%;
      display: grid;
      place-items: center;
      font-size: 12px;
      font-weight: 700;
    }

    .label-pie-legend a {
      justify-self: start;
      text-decoration: none;
      border-radius: 4px;
    }

    .label-pie-legend a:hover span {
      outline: 2px solid currentColor;
      outline-offset: 1px;
    }

    .label-pie-legend a:focus-visible {
      outline: 3px solid #2563eb;
      outline-offset: 2px;
    }

    .label-pie-count,
    .label-pie-pct {
      font-variant-numeric: tabular-nums;
      text-align: right;
      color: #6b7280;
    }

    .label-pie-figure figcaption {
      margin-top: 16px;
      font-size: 13px;
      color: #6b7280;
    }

    /* Below this the legend has to give up a column to keep the longest label on one line. */
    @media (max-width: 768px) {
      .label-pie-body {
        grid-template-columns: 1fr;
        justify-content: stretch;
      }

      .label-pie {
        max-width: 280px;
        margin: 0 auto;
      }
    }

    /* On a phone the unit is what gives way first — the heading above already says these are
       Pull Request counts, and the caption repeats it. */
    @media (max-width: 480px) {
      .label-pie-unit {
        display: none;
      }
    }

    @media (prefers-color-scheme: dark) {
      .label-pie-slice {
        stroke: #1f2937;
      }

      .label-pie-count,
      .label-pie-pct,
      .label-pie-figure figcaption {
        color: #9ca3af;
      }

      .label-pie-legend a:focus-visible {
        outline-color: #93c5fd;
      }
    }

    /* Windows high contrast: keep the slice colours, separate them with the system text colour. */
    @media (forced-colors: active) {
      .label-pie-slice {
        stroke: CanvasText;
        forced-color-adjust: none;
      }

      .label-pie-no {
        forced-color-adjust: none;
      }
    }


""";

    // Monthly page: the daily bar chart, the per-PR cards and the compact bot rows.
    private const string MonthlyPrCss = """
    .month-bar-figure {
      margin: 16px 0 24px 0;
    }

    .month-bar-body {
      width: 100%;
      overflow-x: auto;
    }

    .month-bar {
      max-width: 100%;
      height: auto;
    }

    .month-bar rect {
      fill: #3066a5;
    }

    .month-bar a:hover rect {
      fill: #1f4e8c;
    }

    .month-bar-value,
    .month-bar-day {
      font-size: 11px;
      text-anchor: middle;
      fill: #6b7280;
    }

    .month-bar-figure figcaption {
      margin-top: 8px;
      font-size: 12px;
      color: #6b7280;
    }

    .month-day-head {
      margin-top: 40px;
      scroll-margin-top: 90px;
    }

    .month-day-note {
      margin-left: 6px;
      font-size: 12px;
      font-weight: 400;
      color: #9ca3af;
    }

    .month-day-link {
      margin-left: 10px;
      font-size: 13px;
      font-weight: 500;
      text-decoration: none;
      white-space: nowrap;
    }

    .month-pr {
      border-left: 3px solid #d7e0ee;
      padding: 2px 0 2px 14px;
      margin: 18px 0;
    }

    /* PR titles carry long unbroken identifiers (test names, type names), and the card headings
       are <h4>, which the base stylesheet does not wrap. Without this the page scrolls sideways. */
    .month-pr-title {
      margin: 0 0 4px 0;
      font-size: 16px;
      line-height: 1.5;
      overflow-wrap: anywhere;
      word-break: break-word;
    }

    .month-pr-title a {
      text-decoration: none;
    }

    .month-pr-title a:hover {
      text-decoration: underline;
    }

    .month-pr-meta {
      display: flex;
      flex-wrap: wrap;
      gap: 6px;
      align-items: center;
      margin: 0 0 6px 0;
      font-size: 12px;
      color: #6b7280;
    }

    /* Flex items do not shrink below their content by default: a long label badge would push the
       row past the viewport. */
    .month-pr-meta > * {
      min-width: 0;
      max-width: 100%;
      overflow-wrap: anywhere;
    }

    .month-pr-sep {
      color: #9ca3af;
    }

    /* The overview is Markdig output: a lead <p>, optionally followed by <pre>, <ul> or more <p>.
       The base stylesheet spaces those for a full article, so they are tightened for a card. */
    .month-pr-overview {
      margin: 0;
      font-size: 14px;
      line-height: 1.8;
    }

    .month-pr-overview > p {
      margin: 0 0 8px 0;
    }

    .month-pr-overview > :last-child {
      margin-bottom: 0;
    }

    .month-pr-overview pre {
      max-width: 100%;
      margin: 8px 0;
    }

    .month-pr-overview pre code {
      padding: 10px 12px;
      font-size: 12.5px;
      line-height: 1.6;
    }

    .month-pr-overview ul,
    .month-pr-overview ol {
      margin: 4px 0 8px 0;
      padding-left: 22px;
    }

    .month-pr-overview li {
      margin: 2px 0;
      font-size: 14px;
      line-height: 1.7;
    }

    /* Clamped: only the lead paragraph shows, cut to a few lines; every following block is hidden
       until 続きを読む. Clamping across block children is unreliable in Safari, so the clamp sits on
       the paragraph itself. -webkit-line-clamp counts lines, so each breakpoint uses the line count
       that shows about 200 characters at that content width (14px text, full-width characters). */
    .month-pr-overview.clamped > :not(:first-child) {
      display: none;
    }

    /* An overview that opens with a table keeps that table visible while clamped, so the scroll
       hint after it stays visible too. */
    @media screen {
      .month-pr-overview.clamped > .table-scroll:first-child + .table-scroll-hint {
        display: block;
      }
    }

    .month-pr-overview.clamped > p:first-child {
      display: -webkit-box;
      -webkit-box-orient: vertical;
      -webkit-line-clamp: 3;
      line-clamp: 3;
      overflow: hidden;
      margin-bottom: 0;
    }

    .month-pr-more {
      margin-top: 4px;
      padding: 0;
      border: none;
      background: none;
      color: #1f4e8c;
      font-family: inherit;
      font-size: 12px;
      cursor: pointer;
    }

    .month-pr-more:hover {
      text-decoration: underline;
    }

    .month-bot-group {
      margin: 20px 0 0 0;
      padding: 10px 14px;
      background: #f6f8fa;
      border-radius: 6px;
    }

    .month-bot-head {
      margin: 0 0 6px 0;
      font-size: 13px;
      font-weight: 600;
      color: #6b7280;
    }

    .month-pr-bot {
      margin: 2px 0;
      font-size: 13px;
      line-height: 1.7;
      color: #6b7280;
      overflow-wrap: anywhere;
      word-break: break-word;
    }

    .month-pr-bot a {
      text-decoration: none;
    }

    .month-pr-bot a:hover {
      text-decoration: underline;
    }

    .month-pr-botname {
      margin-left: 8px;
      font-size: 11px;
      color: #9ca3af;
    }

    @media (max-width: 1140px) {
      .month-pr-overview.clamped > p:first-child {
        -webkit-line-clamp: 4;
        line-clamp: 4;
      }
    }

    @media (max-width: 768px) {
      .month-pr-overview.clamped > p:first-child {
        -webkit-line-clamp: 6;
        line-clamp: 6;
      }

      .month-day-link {
        display: block;
        margin-left: 0;
      }
    }

    @media (max-width: 480px) {
      .month-pr-overview.clamped > p:first-child {
        -webkit-line-clamp: 9;
        line-clamp: 9;
      }
    }

    @media (prefers-color-scheme: dark) {
      .month-bar rect {
        fill: #4a86d6;
      }

      .month-bar a:hover rect {
        fill: #7fb0ec;
      }

      .month-bar-value,
      .month-bar-day,
      .month-bar-figure figcaption {
        fill: #9ca3af;
        color: #9ca3af;
      }

      .month-pr {
        border-left-color: #2b3a52;
      }

      .month-pr-meta,
      .month-pr-bot,
      .month-bot-head {
        color: #9ca3af;
      }

      .month-pr-botname {
        color: #6b7280;
      }

      .month-pr-more {
        color: #9dc2ff;
      }

      .month-bot-group {
        background: #161d2b;
      }
    }


""";

    private const string LabelIndexTableCss = """
    .label-index-table {
      width: auto;
      max-width: 100%;
    }

    .label-index-table th:last-child,
    .label-index-table td.label-pr-count {
      white-space: nowrap;
      text-align: right;
    }

    .label-index-table th.sortable {
      cursor: pointer;
      user-select: none;
      white-space: nowrap;
    }

    .label-index-table th.sortable::after {
      content: "\2195";
      margin-left: 6px;
      font-size: 12px;
      opacity: 0.4;
    }

    .label-index-table th.sort-asc::after {
      content: "\2191";
      opacity: 1;
    }

    .label-index-table th.sort-desc::after {
      content: "\2193";
      opacity: 1;
    }
""";
}
