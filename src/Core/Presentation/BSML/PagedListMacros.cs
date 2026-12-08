using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Macros;
using BeatSaberMarkupLanguage.Parser;
using System.Collections.Generic;
using System.IO;
using System.Security;
#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1
using System.Xml;
#else
using System.Xml.Linq;
#endif
using UnityEngine;

namespace ScoreSaber.Core.Presentation.BSML {
    internal abstract class TemplateMacro : BSMLMacro {
        protected abstract string BuildMarkup(Dictionary<string, string> data);

#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1
        public override void Execute(XmlNode node, GameObject parent, Dictionary<string, string> data, BSMLParserParams parserParams, out IEnumerable<BSMLParser.ComponentTypeWithData> components) {
            var document = new XmlDocument();
            using (var reader = XmlReader.Create(new StringReader(BuildMarkup(data)), new XmlReaderSettings { IgnoreComments = true })) {
                document.Load(reader);
            }

            var collected = new List<BSMLParser.ComponentTypeWithData>();
            foreach (XmlNode child in document.DocumentElement.ChildNodes) {
                BSMLParser.instance.HandleNode(child, parent, parserParams, out IEnumerable<BSMLParser.ComponentTypeWithData> childComponents);
                if (childComponents != null) {
                    collected.AddRange(childComponents);
                }
            }

            components = collected;
        }
#else
        public override void Execute(XElement element, GameObject parent, Dictionary<string, string> data, BSMLParserParams parserParams, out IEnumerable<BSMLParser.ComponentTypeWithData> components) {
            XDocument document = XDocument.Parse(BuildMarkup(data), LoadOptions.SetLineInfo);
            var collected = new List<BSMLParser.ComponentTypeWithData>();
            foreach (XElement child in document.Root.Elements()) {
                BsmlParser.Instance.HandleNode(child, parent, parserParams, out IEnumerable<BSMLParser.ComponentTypeWithData> childComponents);
                if (childComponents != null) {
                    collected.AddRange(childComponents);
                }
            }

            components = collected;
        }
#endif

        protected static string Escape(string value) => SecurityElement.Escape(value ?? string.Empty);
    }

    internal sealed class FilterBarMacro : TemplateMacro {
        public override string[] Aliases => new[] { "ss-filter-bar" };

        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]> {
            { "hosts", new[] { "hosts" } },
            { "searchable", new[] { "searchable" } },
            { "searchHint", new[] { "search-hint" } }
        };

        protected override string BuildMarkup(Dictionary<string, string> data) {
            string hosts = Escape(data.TryGetValue("hosts", out string value) ? value : string.Empty);
            bool searchable = data.TryGetValue("searchable", out string searchableValue)
                && string.Equals(searchableValue, "true", System.StringComparison.OrdinalIgnoreCase);
            string searchHint = Escape(data.TryGetValue("searchHint", out string hintValue) && !string.IsNullOrWhiteSpace(hintValue) ? hintValue : "Search");
            string searchControls = searchable
                ? $@"
    <ss-button id='search-button' on-click='open-search' hover-hint='{searchHint}' icon='ScoreSaber.Resources.icons.search.png' text='~search-button-text' font-size='2.5' pref-width='22' pref-height='5' />
    <ss-button active='~has-search' on-click='clear-search' hover-hint='Clear search' icon='ScoreSaber.Resources.icons.close.png' pref-width='5' pref-height='5' />"
                : string.Empty;
            return
$@"<root>
  <ss-row pref-width='120' pref-height='5' child-align='MiddleCenter' spacing='1.2'>
    <macro.for-each hosts='{hosts}'>
      <clickable-image id='pill' on-click='clicked' pref-width='~width' pref-height='5'>
        <ss-row child-align='MiddleCenter' spacing='0.9'>
          <image id='icon' src='~icon' preserve-aspect='true' pref-width='2.6' pref-height='2.6' />
          <text id='label' text='~label' font-size='2.6' bold='true' align='CaplineLeft' />
        </ss-row>
      </clickable-image>
    </macro.for-each>{searchControls}
  </ss-row>
</root>";
        }
    }

    internal sealed class PagedListMacro : TemplateMacro {
        public override string[] Aliases => new[] { "ss-paged-list" };

        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]> {
            { "id", new[] { "id" } },
            { "visibleCells", new[] { "visible-cells" } },
            { "cellSize", new[] { "cell-size" } }
        };

        protected override string BuildMarkup(Dictionary<string, string> data) {
            string id = Escape(data.TryGetValue("id", out string idValue) ? idValue : "list");
            string visibleCells = Escape(data.TryGetValue("visibleCells", out string cellsValue) ? cellsValue : "8");
            string cellSize = Escape(data.TryGetValue("cellSize", out string sizeValue) ? sizeValue : "6.6");
            return
$@"<root>
  <ss-col pref-width='120' pref-height='61.2' spacing='0.4' child-align='UpperCenter'>
    <page-button id='previous-page' direction='Up' interactable='~previous-page-enabled' pref-width='18' pref-height='3.8' on-click='previous-page' hover-hint='Previous page' />
    <stack pref-width='120' pref-height='52.8'>
      <ss-col active='~list-active' pref-width='120' pref-height='52.8' child-align='UpperCenter'>
        <custom-list id='{id}' list-width='120' visible-cells='{visibleCells}' cell-size='{cellSize}' show-scrollbar='false' />
      </ss-col>
      <ss-col active='~loading-active' pref-width='120' pref-height='52.8' child-align='MiddleCenter'>
        <loading-indicator preserve-aspect='true' pref-width='7' pref-height='7' />
      </ss-col>
      <vertical active='~message-active' pref-width='120' pref-height='52.8' child-align='MiddleCenter'>
        <text text='~message-text' font-size='3.2' color='~muted' align='Center' />
      </vertical>
    </stack>
    <page-button id='next-page' direction='Down' interactable='~next-page-enabled' pref-width='18' pref-height='3.8' on-click='next-page' hover-hint='Next page' />
  </ss-col>
</root>";
        }
    }
}
