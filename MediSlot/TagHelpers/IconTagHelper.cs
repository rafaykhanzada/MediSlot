using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace MediSlot.TagHelpers
{
    /// <summary>
    /// Renders a stroke icon from the design's sprite (wwwroot/assets/images/icons.svg).
    /// <example><c>&lt;ms-icon name="calendar" size="18" stroke="2.2" /&gt;</c></example>
    /// The icon takes its colour from the CSS <c>color</c> of its parent (stroke="currentColor").
    /// </summary>
    [HtmlTargetElement("ms-icon", TagStructure = TagStructure.WithoutEndTag)]
    public class IconTagHelper(IFileVersionProvider fileVersionProvider) : TagHelper
    {
        private const string SpritePath = "/assets/images/icons.svg";

        /// <summary>Symbol name without the "i-" prefix, e.g. "calendar".</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Width and height in px (default 20).</summary>
        public double Size { get; set; } = 20;

        /// <summary>Stroke width (default 2).</summary>
        public double Stroke { get; set; } = 2;

        /// <summary>Accessible label. Without one the icon is decorative (aria-hidden).</summary>
        public string? Label { get; set; }

        [ViewContext]
        [HtmlAttributeNotBound]
        public ViewContext ViewContext { get; set; } = default!;

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            var href = fileVersionProvider.AddFileVersionToPath(ViewContext.HttpContext.Request.PathBase, SpritePath);
            var size = Size.ToString(CultureInfo.InvariantCulture);

            output.TagName = "svg";
            output.TagMode = TagMode.StartTagAndEndTag;
            output.Attributes.SetAttribute("width", size);
            output.Attributes.SetAttribute("height", size);
            output.Attributes.SetAttribute("viewBox", "0 0 24 24");
            output.Attributes.SetAttribute("fill", "none");
            output.Attributes.SetAttribute("stroke", "currentColor");
            output.Attributes.SetAttribute("stroke-width", Stroke.ToString(CultureInfo.InvariantCulture));
            output.Attributes.SetAttribute("stroke-linecap", "round");
            output.Attributes.SetAttribute("stroke-linejoin", "round");
            output.Attributes.SetAttribute("focusable", "false");

            if (string.IsNullOrEmpty(Label))
            {
                output.Attributes.SetAttribute("aria-hidden", "true");
            }
            else
            {
                output.Attributes.SetAttribute("role", "img");
                output.Attributes.SetAttribute("aria-label", Label);
            }

            output.Content.SetHtmlContent($"<use href=\"{href}#i-{Name}\"></use>");
        }
    }
}
