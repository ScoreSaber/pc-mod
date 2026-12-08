using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ScoreSaber.Features.Replays.UI {
    internal sealed class ReplayUISprites : IDisposable {
        private const string Prefix = "ScoreSaber.Resources.icons.";
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();

        internal Sprite Play => Load("play");
        internal Sprite Pause => Load("pause");
        internal Sprite Loop => Load("loop");
        internal Sprite Close => Load("close");
        internal Sprite Minus => Load("minus");
        internal Sprite Pin => Load("pin");
        internal Sprite Miss => Load("marker-miss");
        internal Sprite BadCut => Load("marker-bad-cut");
        internal Sprite PauseMarker => Load("marker-pause");

        public void Dispose() {
            foreach (Sprite sprite in _sprites.Values) {
                SpriteFactory.Destroy(sprite);
            }

            _sprites.Clear();
        }

        private Sprite Load(string name) {
            if (!_sprites.TryGetValue(name, out Sprite sprite)) {
                sprite = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), Prefix + name + ".png"));
                _sprites.Add(name, sprite);
            }

            return sprite;
        }
    }
}
