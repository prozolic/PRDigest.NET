using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Renderers;

namespace PRDigest.NET;

// Wraps every Markdig table in <div class="table-scroll">. A table with many columns cannot shrink
// below its longest header words; inside this box it scrolls on its own instead of widening the
// page, which made a whole daily page scroll sideways on a phone.
// This extension owns HTML table rendering: it replaces the HtmlTableRenderer that the pipe and grid
// table extensions register, so it has to be added after UseAdvancedExtensions.
internal sealed class ScrollableTableExtension : IMarkdownExtension
{
    public const string OpeningTag = "<div class=\"table-scroll\">";

    public void Setup(MarkdownPipelineBuilder pipeline) { }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer htmlRenderer)
        {
            htmlRenderer.ObjectRenderers.ReplaceOrAdd<HtmlTableRenderer>(new ScrollableTableRenderer());
        }
    }

    private sealed class ScrollableTableRenderer : HtmlTableRenderer
    {
        protected override void Write(HtmlRenderer renderer, Table table)
        {
            if (renderer.EnableHtmlForBlock)
            {
                renderer.EnsureLine();
                renderer.WriteLine(OpeningTag);
            }

            base.Write(renderer, table);

            if (renderer.EnableHtmlForBlock)
            {
                renderer.EnsureLine();
                renderer.WriteLine("</div>");
            }
        }
    }
}