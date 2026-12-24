using Anthropic.Models.Messages;

namespace PRDigest.NET;

internal static class Constants
{
    public const string Owner = "dotnet";
    public const string Repository = "runtime";
    public const string FullRepository = $"{Owner}/{Repository}";

    public const Model SummaryModel = Model.ClaudeSonnet5_6; // Claude Sonnet 5.6
    public const Effort SummaryEffort = Effort.Medium;
    public const int SummaryMaxTokens = 8192;

    public const string RefusedSummary = """
    #### 概要
    この Pull Request は、安全性に関する判定により要約を生成できませんでした。変更内容は元の Pull Request を参照してください。
    """;
}