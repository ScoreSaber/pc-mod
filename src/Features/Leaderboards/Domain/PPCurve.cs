using System.Collections.Generic;

namespace ScoreSaber.Features.Leaderboards.Domain {
    internal sealed class PPCurve {
        private readonly double _maxPP;
        private readonly List<List<double>> _points;

        internal PPCurve(double maxPP, List<List<double>> descendingPoints) {
            _maxPP = maxPP;
            _points = descendingPoints;
        }

        internal double PP(double accuracy) {
            if (accuracy >= _points[0][0]) {
                return _maxPP * _points[0][1];
            }

            int lower = _points.FindIndex(point => point[0] <= accuracy);
            if (lower < 0) {
                return 0d;
            }

            double lowerAccuracy = _points[lower][0];
            double lowerMultiplier = _points[lower][1];
            double progress = (accuracy - lowerAccuracy) / (_points[lower - 1][0] - lowerAccuracy);
            return _maxPP * (lowerMultiplier + (_points[lower - 1][1] - lowerMultiplier) * progress);
        }
    }
}
