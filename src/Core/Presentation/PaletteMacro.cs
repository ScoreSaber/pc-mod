using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Macros;
using BeatSaberMarkupLanguage.Parser;
using ScoreSaber.Features.Leaderboards.UI;
using System;
using System.Collections.Generic;
using System.Linq;
#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1
using System.Xml;
#else
using System.Xml.Linq;
#endif
using UnityEngine;

namespace ScoreSaber.Core.Presentation {
    internal sealed class PaletteMacro : BSMLMacro {
        public override string[] Aliases => new[] { "ss-palette" };

        public override Dictionary<string, string[]> Props => new Dictionary<string, string[]>();

#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1
        public override void Execute(XmlNode node, GameObject parent, Dictionary<string, string> data, BSMLParserParams parserParams, out IEnumerable<BSMLParser.ComponentTypeWithData> components) {
            Define(parserParams.values);
            components = Enumerable.Empty<BSMLParser.ComponentTypeWithData>();
        }
#else
        public override void Execute(XElement element, GameObject parent, Dictionary<string, string> data, BSMLParserParams parserParams, out IEnumerable<BSMLParser.ComponentTypeWithData> components) {
            Define(parserParams.Values);
            components = Enumerable.Empty<BSMLParser.ComponentTypeWithData>();
        }
#endif

        private static void Define(Dictionary<string, BSMLValue> values) {
            foreach ((string name, Color color) in LeaderboardStyle.MarkupColors) {
                if (values.ContainsKey(name)) {
                    throw new InvalidOperationException($"'{name}' is a palette colour, rename the host's value");
                }

                values.Add(name, new BSMLStringValue("#" + ColorUtility.ToHtmlStringRGBA(color), name));
            }
        }
    }
}
