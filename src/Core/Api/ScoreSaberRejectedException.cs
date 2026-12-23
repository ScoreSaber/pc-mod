using System;

namespace ScoreSaber.Core.Api {
    internal class ScoreSaberRejectedException : Exception {
        internal ScoreSaberRejectedException(string message, Exception innerException) : base(message, innerException) { }
    }
}
