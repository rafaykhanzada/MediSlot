using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace MediSlot.TagHelpers
{
    /// <summary>
    /// A guide's section heading: <c>&lt;docs-h2 id="statuses"&gt;The statuses&lt;/docs-h2&gt;</c> renders the h2 and
    /// records it, so the guide page can list it under "On this page" (rendered after the article).
    /// </summary>
    [HtmlTargetElement("docs-h2")]
    public class DocsHeadingTagHelper : TagHelper
    {
        public const string ItemsKey = "docs-toc";

        public string Id { get; set; } = string.Empty;

        [ViewContext]
        [HtmlAttributeNotBound]
        public ViewContext ViewContext { get; set; } = default!;

        public static List<(string Id, string Label)> Toc(HttpContext http)
        {
            if (http.Items[ItemsKey] is not List<(string, string)> list)
                http.Items[ItemsKey] = list = [];
            return list;
        }

        public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
        {
            var label = (await output.GetChildContentAsync()).GetContent();
            Toc(ViewContext.HttpContext).Add((Id, System.Net.WebUtility.HtmlDecode(label).Trim()));
            output.TagName = "h2";
            output.Attributes.SetAttribute("id", Id);
            output.Attributes.SetAttribute("class", "msd-article__h2");
        }
    }
}
