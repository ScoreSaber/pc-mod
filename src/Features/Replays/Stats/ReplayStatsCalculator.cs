using ScoreSaber.Core.Api.Generated;
using ScoreSaber.Features.Replays.Format;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ScoreSaber.Features.Replays.Stats {
    internal static class ReplayStatsCalculator {
        private const int NormalMaxBeforeCutScore = 70;
        private const int NormalMaxAfterCutScore = 30;
        private const double SaberLength = 0.995d;
        private const int AccTimelineResolution = 100;
        private const double SmoothPeriodPct = 0.02d;
        private const double WeightSteepness = 3.0d;

        private const int SummaryMidlanes = 0;
        private const int SummaryOuterlanes = 1;
        private const int SummaryCrossovers = 2;
        private const int SummaryForehands = 3;
        private const int SummaryBackhands = 4;
        private static readonly string[] SummaryLabels = { "midlanes", "outerlanes", "crossovers", "forehands", "backhands" };

        private static readonly Dictionary<int, int> CutDirToGrid = new Dictionary<int, int> {
            { 4, 0 }, // UpLeft
            { 0, 1 }, // Up
            { 5, 2 }, // UpRight
            { 2, 3 }, // Left
            { 8, 4 }, // Any / Dot
            { 3, 5 }, // Right
            { 6, 6 }, // DownLeft
            { 1, 7 }, // Down
            { 7, 8 }  // DownRight
        };

        internal static ScoreStatsResponse Calculate(ReplayFile replay) {
            if (replay == null) {
                throw new ArgumentNullException(nameof(replay));
            }

            List<NoteEvent> notes = replay.noteKeyframes ?? new List<NoteEvent>();
            List<VRPoseGroup> poses = replay.poseKeyframes ?? new List<VRPoseGroup>();
            List<HeightEvent> heights = replay.heightKeyframes ?? new List<HeightEvent>();
            List<PauseEvent> pauses = replay.pauseKeyframes ?? new List<PauseEvent>();
            Metadata metadata = replay.metadata;

            bool pre140 = metadata.GameVersion == null || metadata.GameVersion < RelevantGameVersions.Version_1_40;
            SimulationResult simulation = Simulate(notes, pre140);

            int replayLength = poses.Count > 0 ? (int)Math.Floor(poses[poses.Count - 1].Time) : 0;
            NoteStruct? last = simulation.Structs.Count > 0 ? simulation.Structs[simulation.Structs.Count - 1] : (NoteStruct?)null;

            var stats = new ScoreStatsResponse {
                TotalScore = last.HasValue ? last.Value.TotalScore : 0d,
                MaxScore = last.HasValue ? last.Value.MaxScore : 0d,
                Passed = ReplayPassed(metadata),
                FailTime = metadata.FailTime,
                EndTime = poses.Count > 0 ? poses[poses.Count - 1].Time : 0d,
                MaxCombo = simulation.MaxCombo,
                Max115Streak = simulation.Max115Streak,
                FcAcc = simulation.FcAcc,

                NoteSpawnOffset = metadata.NoteSpawnOffset,
                JumpDistance = metadata.JumpDistance,
                PauseCount = pauses.Count,
                PauseTotalDurationSeconds = pauses.Sum(pause => (double)pause.Duration) / 1000d,
                AverageHeight = heights.Count > 0 ? Average(heights, h => h.Height) : metadata.InitialHeight,
                AverageHeadPosition = new ScoreStatsResponseAverageHeadPosition {
                    X = Average(poses, p => p.Head.Position.X),
                    Y = Average(poses, p => p.Head.Position.Y),
                    Z = Average(poses, p => p.Head.Position.Z)
                },

                ScoreGraph = CalcScoreGraph(simulation.Structs, replayLength),
                GridCutDetails = CalcGridCutDetails(notes, poses, pre140),
                HandSummary = CalcHandSummary(notes, poses, pre140),
                AccuracyDistribution = CalcAccuracyDistribution(notes, pre140),
                AccuracyTimeline = CalcAccuracyTimeline(notes, pre140),
                UnderswingStats = CalcUnderswingStats(notes, pre140)
            };

            ApplyPerHand(stats, notes, poses, pre140);
            return stats;
        }

        private static bool ReplayPassed(Metadata metadata) {
            bool hasNoFail = metadata.Modifiers != null && metadata.Modifiers.Any(m => string.Equals(m, "NF", StringComparison.OrdinalIgnoreCase));
            return metadata.FailTime < 0.01f || hasNoFail;
        }

        private static SimulationResult Simulate(List<NoteEvent> notes, bool pre140) {
            var structs = new List<NoteStruct>(notes.Count);
            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                int scoringType = note.NoteID.ScoringType ?? (int)ScoringType_1_40.Normal;
                structs.Add(new NoteStruct {
                    Score = CalculateNoteScore(note, pre140),
                    Time = note.Time,
                    IsBlock = note.EventType != NoteEventType.Bomb,
                    ScoringType = scoringType
                });
            }

            structs.Sort((a, b) => a.Time.CompareTo(b.Time));

            bool potentiallyPoodle = DetectPoodle(notes, pre140);
            var normal = new MultiplierCounter();
            var max = new MultiplierCounter();
            int score = 0;
            int maxScore = 0;
            int fcScore = 0;
            int combo = 0;
            int maxCombo = 0;
            int streak = 0;
            int max115Streak = 0;
            double energy = 0.5d;
            double currentFcAcc = 1d;

            for (int i = 0; i < structs.Count; i++) {
                NoteStruct note = structs[i];
                NoteScoreDefinition def = GetScoreDefinition(note.ScoringType, pre140);
                int maxForNote = def.MaxPossibleScore;
                bool isChainLink = IsChainLink(note.ScoringType, pre140);

                if (note.IsBlock) {
                    max.Increase();
                    maxScore += max.Multiplier * maxForNote;
                }

                if (note.Score < 0) {
                    normal.Decrease();
                    combo = 0;
                    if (note.IsBlock) {
                        fcScore += RoundJs(max.Multiplier * maxForNote * currentFcAcc);
                    }

                    switch (note.Score) {
                        case -2:
                            energy -= isChainLink ? 0.025d : 0.1d;
                            break;
                        case -3:
                        case -4:
                            energy -= isChainLink ? 0.03d : 0.15d;
                            break;
                    }
                } else {
                    normal.Increase();
                    combo++;
                    score += normal.Multiplier * note.Score;
                    fcScore += max.Multiplier * note.Score;
                    energy += isChainLink ? 1d / 500d : 0.01d;
                    if (energy > 1d) {
                        energy = 1d;
                    }
                }

                if (energy < 0d) {
                    energy = 0d;
                }

                if (!potentiallyPoodle && !isChainLink) {
                    if (note.Score == 115) {
                        streak++;
                    } else if (note.IsBlock) {
                        if (streak > max115Streak) {
                            max115Streak = streak;
                        }
                        streak = 0;
                    }
                }

                if (combo > maxCombo) {
                    maxCombo = combo;
                }

                note.TotalScore = score;
                note.MaxScore = maxScore;
                note.Combo = combo;
                note.Energy = energy;
                note.Accuracy = note.IsBlock && maxScore > 0 ? (double)score / maxScore : 0d;
                structs[i] = note;

                currentFcAcc = maxScore > 0 ? (double)fcScore / maxScore : 1d;
            }

            if (streak > max115Streak) {
                max115Streak = streak;
            }

            return new SimulationResult(structs, maxCombo, potentiallyPoodle ? (double?)null : max115Streak, currentFcAcc);
        }

        private static void ApplyPerHand(ScoreStatsResponse stats, List<NoteEvent> notes, List<VRPoseGroup> poses, bool pre140) {
            double[] leftAvg = new double[3];
            int[] leftCount = new int[3];
            double[] rightAvg = new double[3];
            int[] rightCount = new int[3];

            double accLeft = 0d, accRight = 0d, leftTd = 0d, rightTd = 0d;
            double leftPre = 0d, rightPre = 0d, leftPost = 0d, rightPost = 0d;
            double leftTimingSum = 0d, rightTimingSum = 0d;
            int leftGoodCuts = 0, rightGoodCuts = 0;
            int leftMiss = 0, rightMiss = 0, leftBadCuts = 0, rightBadCuts = 0, leftBombs = 0, rightBombs = 0;
            double leftHitOffsetSum = 0d, rightHitOffsetSum = 0d;
            int leftHitOffsetCount = 0, rightHitOffsetCount = 0;

            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                bool left = note.NoteID.ColorType == 0;

                switch (note.EventType) {
                    case NoteEventType.BadCut:
                        if (note.SaberType == 0) {
                            leftBadCuts++;
                        } else {
                            rightBadCuts++;
                        }
                        break;
                    case NoteEventType.Miss:
                        if (left) {
                            leftMiss++;
                        } else {
                            rightMiss++;
                        }
                        break;
                    case NoteEventType.Bomb:
                        if (left) {
                            leftBombs++;
                        } else {
                            rightBombs++;
                        }
                        break;
                    case NoteEventType.GoodCut:
                        if (note.TimeDeviation.HasValue) {
                            if (left) {
                                leftGoodCuts++;
                                leftTimingSum += note.TimeDeviation.Value;
                            } else {
                                rightGoodCuts++;
                                rightTimingSum += note.TimeDeviation.Value;
                            }
                        }

                        NoteScoreDefinition def = GetScoreDefinition(note.NoteID.ScoringType, pre140);
                        int score = CalculateNoteScore(note, pre140);
                        if (score <= 0) {
                            break;
                        }

                        CutScoreComponents cut = CalculateGoodCutScore(note, def);
                        if (left) {
                            if (IsBeforeCutScored(def) && note.BeforeCutRating < 5f) {
                                leftAvg[0] += cut.Before;
                                leftPre += note.BeforeCutRating;
                                leftCount[0]++;
                            }
                            if (IsCenterAccuracyScored(def)) {
                                leftAvg[1] += cut.Acc;
                                accLeft += score;
                                if (def.MaxAfterCutScore == 0) {
                                    accLeft += NormalMaxAfterCutScore;
                                }
                                if (def.MaxBeforeCutScore == 0) {
                                    accLeft += NormalMaxBeforeCutScore;
                                }
                                leftTd += Math.Abs(note.CutNormal.Z);
                                leftCount[1]++;
                            }
                            if (IsAfterCutScored(def) && note.AfterCutRating < 5f) {
                                leftAvg[2] += cut.After;
                                leftPost += note.AfterCutRating;
                                leftCount[2]++;
                            }
                        } else {
                            if (IsBeforeCutScored(def) && note.BeforeCutRating < 5f) {
                                rightAvg[0] += cut.Before;
                                rightPre += note.BeforeCutRating;
                                rightCount[0]++;
                            }
                            if (IsCenterAccuracyScored(def)) {
                                rightAvg[1] += cut.Acc;
                                accRight += score;
                                if (def.MaxAfterCutScore == 0) {
                                    accRight += NormalMaxAfterCutScore;
                                }
                                if (def.MaxBeforeCutScore == 0) {
                                    accRight += NormalMaxBeforeCutScore;
                                }
                                rightTd += Math.Abs(note.CutNormal.Z);
                                rightCount[1]++;
                            }
                            if (IsAfterCutScored(def) && note.AfterCutRating < 5f) {
                                rightAvg[2] += cut.After;
                                rightPost += note.AfterCutRating;
                                rightCount[2]++;
                            }
                        }

                        VRPoseGroup? pose = NearestPose(poses, note.Time);
                        if (pose.HasValue) {
                            double offset = SaberHitOffset(note, pose.Value);
                            if (left) {
                                leftHitOffsetSum += offset;
                                leftHitOffsetCount++;
                            } else {
                                rightHitOffsetSum += offset;
                                rightHitOffsetCount++;
                            }
                        }
                        break;
                }
            }

            for (int i = 0; i < 3; i++) {
                if (leftCount[i] > 0) {
                    leftAvg[i] /= leftCount[i];
                }
                if (rightCount[i] > 0) {
                    rightAvg[i] /= rightCount[i];
                }
            }

            if (leftCount[0] > 0) {
                leftPre /= leftCount[0];
            }
            if (rightCount[0] > 0) {
                rightPre /= rightCount[0];
            }
            if (leftCount[1] > 0) {
                accLeft /= leftCount[1];
                leftTd /= leftCount[1];
            }
            if (rightCount[1] > 0) {
                accRight /= rightCount[1];
                rightTd /= rightCount[1];
            }
            if (leftCount[2] > 0) {
                leftPost /= leftCount[2];
            }
            if (rightCount[2] > 0) {
                rightPost /= rightCount[2];
            }

            stats.AccLeft = accLeft;
            stats.AccRight = accRight;
            stats.LeftPreswing = leftPre;
            stats.RightPreswing = rightPre;
            stats.LeftPostswing = leftPost;
            stats.RightPostswing = rightPost;
            stats.LeftTimeDependence = leftTd;
            stats.RightTimeDependence = rightTd;
            stats.LeftTiming = leftGoodCuts > 0 ? leftTimingSum / leftGoodCuts : 0d;
            stats.RightTiming = rightGoodCuts > 0 ? rightTimingSum / rightGoodCuts : 0d;
            stats.LeftAverageCut = new List<double> { leftAvg[0], leftAvg[1], leftAvg[2] };
            stats.RightAverageCut = new List<double> { rightAvg[0], rightAvg[1], rightAvg[2] };
            stats.LeftMiss = leftMiss;
            stats.RightMiss = rightMiss;
            stats.LeftBadCuts = leftBadCuts;
            stats.RightBadCuts = rightBadCuts;
            stats.LeftBombs = leftBombs;
            stats.RightBombs = rightBombs;
            stats.LeftSaberHitOffset = leftHitOffsetCount > 0 ? leftHitOffsetSum / leftHitOffsetCount : 0d;
            stats.RightSaberHitOffset = rightHitOffsetCount > 0 ? rightHitOffsetSum / rightHitOffsetCount : 0d;
        }

        private static List<double> CalcScoreGraph(List<NoteStruct> structs, int replayLength) {
            if (replayLength <= 0) {
                return new List<double>();
            }

            var graph = new List<double>(replayLength);
            int si = 0;
            for (int i = 0; i < replayLength; i++) {
                double sum = 0d;
                int count = 0;
                while (si < structs.Count && structs[si].Time < i + 1) {
                    sum += structs[si].Accuracy;
                    si++;
                    count++;
                }

                double value = count > 0 ? sum / count : (i == 0 ? 1.0d : graph[i - 1]);
                graph.Add(value);
            }

            return graph;
        }

        private static ScoreStatsResponseGridCutDetails CalcGridCutDetails(List<NoteEvent> notes, List<VRPoseGroup> poses, bool pre140) {
            var gridAccumulators = new GridCellAccumulator[12];
            for (int i = 0; i < 12; i++) {
                gridAccumulators[i] = new GridCellAccumulator();
            }

            var summaryGrids = new List<List<ScoreStatsResponseGridCutDetailsSummaryGridsItemItem>>(5);
            for (int g = 0; g < 5; g++) {
                var cells = new List<ScoreStatsResponseGridCutDetailsSummaryGridsItemItem>(12);
                for (int c = 0; c < 12; c++) {
                    cells.Add(new ScoreStatsResponseGridCutDetailsSummaryGridsItemItem());
                }
                summaryGrids.Add(cells);
            }

            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                if (note.EventType != NoteEventType.GoodCut) {
                    continue;
                }

                NoteScoreDefinition def = GetScoreDefinition(note.NoteID.ScoringType, pre140);
                if (!IsCenterAccuracyScored(def)) {
                    continue;
                }

                CutScoreComponents cutScore = CalculateGoodCutScore(note, def);
                int gi = MainGridIndex(note.NoteID.LineLayer, note.NoteID.LineIndex);
                int ci = CutDirToGrid.TryGetValue(note.NoteID.CutDirection, out int mappedDir) ? mappedDir : 4;
                bool isLeft = note.SaberType == 0;

                GridCellAccumulator cell = gridAccumulators[gi];
                cell.Count++;
                cell.Score += cutScore.Total;

                DirectionalGridCutAccumulator secondary = isLeft ? cell.Left[ci] : cell.Right[ci];
                secondary.Count++;
                secondary.Score += cutScore.Total;
                secondary.Before += cutScore.Before;
                secondary.After += cutScore.After;
                secondary.Accuracy += cutScore.Acc;
                double cutAngle = CutAngleRadians(note);
                secondary.AngleX += Math.Cos(cutAngle);
                secondary.AngleY += Math.Sin(cutAngle);
                secondary.Offset += SignedCutOffset(note);

                int laneGroup = GetLaneSummaryGroup(note.NoteID.LineIndex, note.SaberType);
                summaryGrids[laneGroup][gi].Count++;
                summaryGrids[laneGroup][gi].AvgScore += cutScore.Total;

                int parityGroup = GetParitySummaryGroup(note, poses);
                summaryGrids[parityGroup][gi].Count++;
                summaryGrids[parityGroup][gi].AvgScore += cutScore.Total;
            }

            var grid = new List<ScoreStatsResponseGridCutDetailsGridItem>(12);
            for (int i = 0; i < 12; i++) {
                GridCellAccumulator cell = gridAccumulators[i];
                var item = new ScoreStatsResponseGridCutDetailsGridItem {
                    Count = cell.Count,
                    AvgScore = cell.Count > 0 ? cell.Score / cell.Count : 0d,
                    Left = new List<ScoreStatsResponseGridCutDetailsGridItemLeftItem>(9),
                    Right = new List<ScoreStatsResponseGridCutDetailsGridItemRightItem>(9)
                };

                for (int d = 0; d < 9; d++) {
                    item.Left.Add(FinishLeftDirectional(cell.Left[d]));
                    item.Right.Add(FinishRightDirectional(cell.Right[d]));
                }

                grid.Add(item);
            }

            for (int g = 0; g < summaryGrids.Count; g++) {
                List<ScoreStatsResponseGridCutDetailsSummaryGridsItemItem> sg = summaryGrids[g];
                for (int c = 0; c < sg.Count; c++) {
                    if (sg[c].Count > 0d) {
                        sg[c].AvgScore /= sg[c].Count;
                    }
                }
            }

            return new ScoreStatsResponseGridCutDetails {
                Grid = grid,
                SummaryGrids = summaryGrids
            };
        }

        private static List<ScoreStatsResponseHandSummaryItem> CalcHandSummary(List<NoteEvent> notes, List<VRPoseGroup> poses, bool pre140) {
            var groups = new List<ScoreStatsResponseHandSummaryItem>(SummaryLabels.Length);
            for (int i = 0; i < SummaryLabels.Length; i++) {
                groups.Add(new ScoreStatsResponseHandSummaryItem {
                    Label = SummaryLabels[i],
                    Left = new ScoreStatsResponseHandSummaryItemLeft(),
                    Right = new ScoreStatsResponseHandSummaryItemRight()
                });
            }

            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                if (note.EventType != NoteEventType.GoodCut) {
                    continue;
                }

                NoteScoreDefinition def = GetScoreDefinition(note.NoteID.ScoringType, pre140);
                if (!IsCenterAccuracyScored(def)) {
                    continue;
                }

                int score = CalculateGoodCutScore(note, def).Total;
                double td = Math.Abs(note.CutNormal.Z);
                bool isLeft = note.SaberType == 0;

                int laneIdx = GetLaneSummaryGroup(note.NoteID.LineIndex, note.SaberType);
                AddToHandSummary(groups[laneIdx], isLeft, score, td);

                int parityIdx = GetParitySummaryGroup(note, poses);
                AddToHandSummary(groups[parityIdx], isLeft, score, td);
            }

            for (int i = 0; i < groups.Count; i++) {
                ScoreStatsResponseHandSummaryItem g = groups[i];
                if (g.Left.Count > 0d) {
                    g.Left.AvgScore /= g.Left.Count;
                    g.Left.AvgTd /= g.Left.Count;
                }
                if (g.Right.Count > 0d) {
                    g.Right.AvgScore /= g.Right.Count;
                    g.Right.AvgTd /= g.Right.Count;
                }
            }

            return groups;
        }

        private static void AddToHandSummary(ScoreStatsResponseHandSummaryItem group, bool isLeft, int score, double td) {
            if (isLeft) {
                group.Left.Count++;
                group.Left.AvgScore += score;
                group.Left.AvgTd += td;
            } else {
                group.Right.Count++;
                group.Right.AvgScore += score;
                group.Right.AvgTd += td;
            }
        }

        private static ScoreStatsResponseAccuracyDistribution CalcAccuracyDistribution(List<NoteEvent> notes, bool pre140) {
            double[] leftCount = new double[16];
            double[] rightCount = new double[16];
            double[] leftTdAcc = new double[16];
            double[] rightTdAcc = new double[16];
            int leftTotal = 0;
            int rightTotal = 0;

            double[] timingMeans = new double[16];
            var timingBuckets = new List<double>[16];
            for (int i = 0; i < 16; i++) {
                timingBuckets[i] = new List<double>();
            }

            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                if (note.EventType != NoteEventType.GoodCut) {
                    continue;
                }

                NoteScoreDefinition def = GetScoreDefinition(note.NoteID.ScoringType, pre140);
                if (!IsCenterAccuracyScored(def)) {
                    continue;
                }

                int accBucket = Math.Max(0, Math.Min(15, CalculateCenterAccuracyScore(note, def)));
                double td = Math.Abs(note.CutNormal.Z);
                bool isLeft = note.SaberType == 0;

                if (isLeft) {
                    leftTotal++;
                    leftCount[accBucket]++;
                    leftTdAcc[accBucket] += td;
                } else {
                    rightTotal++;
                    rightCount[accBucket]++;
                    rightTdAcc[accBucket] += td;
                }

                if (note.TimeDeviation.HasValue) {
                    timingMeans[accBucket] += note.TimeDeviation.Value;
                    timingBuckets[accBucket].Add(note.TimeDeviation.Value);
                }
            }

            var leftTd = new List<double?>(16);
            var rightTd = new List<double?>(16);
            var timingStdDev = new List<double?>(16);

            for (int i = 0; i < 16; i++) {
                double totalInBucket = leftCount[i] + rightCount[i];
                leftTd.Add(leftCount[i] > 0d ? leftTdAcc[i] / leftCount[i] : (double?)null);
                rightTd.Add(rightCount[i] > 0d ? rightTdAcc[i] / rightCount[i] : (double?)null);

                double mean = totalInBucket > 0d ? timingMeans[i] / totalInBucket : 0d;
                timingStdDev.Add(StandardDeviation(timingBuckets[i], mean));

                if (leftTotal > 0) {
                    leftCount[i] /= leftTotal;
                }
                if (rightTotal > 0) {
                    rightCount[i] /= rightTotal;
                }
            }

            return new ScoreStatsResponseAccuracyDistribution {
                LeftTotal = leftTotal,
                RightTotal = rightTotal,
                LeftCount = new List<double>(leftCount),
                RightCount = new List<double>(rightCount),
                LeftTd = leftTd,
                RightTd = rightTd,
                TimingStdDev = timingStdDev
            };
        }

        private static ScoreStatsResponseAccuracyTimeline CalcAccuracyTimeline(List<NoteEvent> notes, bool pre140) {
            var result = new ScoreStatsResponseAccuracyTimeline {
                Times = new List<double>(),
                Left = new ScoreStatsResponseAccuracyTimelineLeft(),
                Right = new ScoreStatsResponseAccuracyTimelineRight(),
                Total = new ScoreStatsResponseAccuracyTimelineTotal()
            };

            var goodNotes = new List<(NoteEvent Note, CutScoreComponents Cut)>(notes.Count);
            double lastTime = 0d;
            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                if (note.EventType != NoteEventType.GoodCut) {
                    continue;
                }

                NoteScoreDefinition def = GetScoreDefinition(note.NoteID.ScoringType, pre140);
                if (!IsCenterAccuracyScored(def)) {
                    continue;
                }

                goodNotes.Add((note, CalculateGoodCutScore(note, def)));
                if (note.Time > lastTime) {
                    lastTime = note.Time;
                }
            }

            if (goodNotes.Count == 0 || lastTime <= 0d) {
                return result;
            }

            double bellWidth = lastTime * SmoothPeriodPct;
            for (int i = 0; i < AccTimelineResolution; i++) {
                double time = lastTime * ((double)i / (AccTimelineResolution - 1));
                double leftFull = 0d, leftActual = 0d, leftWeight = 0d;
                double rightFull = 0d, rightActual = 0d, rightWeight = 0d;
                double totalFull = 0d, totalActual = 0d, totalWeight = 0d;

                for (int j = 0; j < goodNotes.Count; j++) {
                    (NoteEvent note, CutScoreComponents cut) = goodNotes[j];
                    double w = DistanceWeight(note.Time - time, bellWidth);
                    double fullSwing = cut.Acc + NormalMaxBeforeCutScore + NormalMaxAfterCutScore;
                    double actual = cut.Acc + cut.Before + cut.After;

                    totalFull += fullSwing * w;
                    totalActual += actual * w;
                    totalWeight += w;

                    if (note.SaberType == 0) {
                        leftFull += fullSwing * w;
                        leftActual += actual * w;
                        leftWeight += w;
                    } else {
                        rightFull += fullSwing * w;
                        rightActual += actual * w;
                        rightWeight += w;
                    }
                }

                bool hasData = false;
                if (leftWeight > 0d) {
                    result.Left.FullSwing.Add(leftFull / leftWeight);
                    result.Left.Actual.Add(leftActual / leftWeight);
                    hasData = true;
                }
                if (rightWeight > 0d) {
                    result.Right.FullSwing.Add(rightFull / rightWeight);
                    result.Right.Actual.Add(rightActual / rightWeight);
                    hasData = true;
                }
                if (totalWeight > 0d) {
                    result.Total.FullSwing.Add(totalFull / totalWeight);
                    result.Total.Actual.Add(totalActual / totalWeight);
                    hasData = true;
                }

                if (hasData) {
                    result.Times.Add(time);
                }
            }

            return result;
        }

        private static ScoreStatsResponseUnderswingStats CalcUnderswingStats(List<NoteEvent> notes, bool pre140) {
            var normal = new MultiplierCounter();
            var fc = new MultiplierCounter();

            int count = 0;
            int fcScore = 0;
            int fullSwingScore = 0;
            int fullSwingFcScore = 0;
            int maxCutScore = 0;
            int maxSongScore = 0;

            for (int i = 0; i < notes.Count; i++) {
                NoteEvent note = notes[i];
                if (note.EventType == NoteEventType.Bomb) {
                    normal.Decrease();
                    continue;
                }

                NoteScoreDefinition def = GetScoreDefinition(note.NoteID.ScoringType, pre140);
                int maxForNote = def.MaxPossibleScore;
                if (maxForNote == 0) {
                    continue;
                }

                fc.Increase();

                switch (note.EventType) {
                    case NoteEventType.GoodCut:
                        CutScoreComponents cut = CalculateGoodCutScore(note, def);
                        int actual = cut.Before + cut.After + cut.Acc;
                        int full = cut.Acc + def.MaxBeforeCutScore + def.MaxAfterCutScore + def.FixedCutScore;

                        count++;
                        normal.Increase();

                        fullSwingScore += full * normal.Multiplier;
                        fcScore += actual * fc.Multiplier;
                        fullSwingFcScore += full * fc.Multiplier;
                        maxCutScore += maxForNote * fc.Multiplier;
                        break;
                    case NoteEventType.BadCut:
                    case NoteEventType.Miss:
                        normal.Decrease();
                        break;
                }

                maxSongScore += maxForNote * fc.Multiplier;
            }

            return new ScoreStatsResponseUnderswingStats {
                Count = count,
                FcScore = fcScore,
                FullSwingScore = fullSwingScore,
                FullSwingFcScore = fullSwingFcScore,
                MaxCutScore = maxCutScore,
                FcAcc = maxCutScore > 0 ? ((double)fcScore / maxCutScore) * 100d : 0d,
                FullSwingAcc = maxSongScore > 0 ? ((double)fullSwingScore / maxSongScore) * 100d : 0d,
                FullSwingFcAcc = maxCutScore > 0 ? ((double)fullSwingFcScore / maxCutScore) * 100d : 0d
            };
        }

        private static NoteScoreDefinition GetScoreDefinition(int? scoringType, bool pre140) {
            int value = scoringType ?? (int)ScoringType_1_40.Normal;
            if (pre140) {
                switch ((ScoringType_pre1_40)value) {
                    case ScoringType_pre1_40.Ignore:
                    case ScoringType_pre1_40.NoScore:
                        return new NoteScoreDefinition(0, 0, 0, 0, 0, 0);
                    case ScoringType_pre1_40.SliderHead:
                        return new NoteScoreDefinition(15, 0, 70, 30, 30, 0);
                    case ScoringType_pre1_40.SliderTail:
                        return new NoteScoreDefinition(15, 70, 70, 0, 30, 0);
                    case ScoringType_pre1_40.BurstSliderHead:
                        return new NoteScoreDefinition(15, 0, 70, 0, 0, 0);
                    case ScoringType_pre1_40.BurstSliderElement:
                        return new NoteScoreDefinition(0, 0, 0, 0, 0, 20);
                    default:
                        return new NoteScoreDefinition(15, 0, 70, 0, 30, 0);
                }
            }

            switch ((ScoringType_1_40)value) {
                case ScoringType_1_40.Ignore:
                case ScoringType_1_40.NoScore:
                    return new NoteScoreDefinition(0, 0, 0, 0, 0, 0);
                case ScoringType_1_40.ArcHead:
                case ScoringType_1_40.ChainHeadArcHead:
                    return new NoteScoreDefinition(15, 0, 70, 30, 30, 0);
                case ScoringType_1_40.ArcTail:
                    return new NoteScoreDefinition(15, 70, 70, 0, 30, 0);
                case ScoringType_1_40.ChainHead:
                    return new NoteScoreDefinition(15, 0, 70, 0, 0, 0);
                case ScoringType_1_40.ChainLink:
                case ScoringType_1_40.ChainLinkArcHead:
                    return new NoteScoreDefinition(0, 0, 0, 0, 0, 20);
                case ScoringType_1_40.ArcHeadArcTail:
                case ScoringType_1_40.ChainHeadArcTail:
                case ScoringType_1_40.ChainHeadArcHeadArcTail:
                    return new NoteScoreDefinition(15, 70, 70, 30, 30, 0);
                default:
                    return new NoteScoreDefinition(15, 0, 70, 0, 30, 0);
            }
        }

        private static bool IsChainLink(int scoringType, bool pre140) =>
            pre140
                ? scoringType == (int)ScoringType_pre1_40.BurstSliderElement
                : scoringType == (int)ScoringType_1_40.ChainLink || scoringType == (int)ScoringType_1_40.ChainLinkArcHead;

        private static bool IsCenterAccuracyScored(NoteScoreDefinition def) => def.MaxCenterDistanceCutScore > 0 && def.FixedCutScore == 0;
        private static bool IsBeforeCutScored(NoteScoreDefinition def) => def.MinBeforeCutScore < def.MaxBeforeCutScore;
        private static bool IsAfterCutScored(NoteScoreDefinition def) => def.MinAfterCutScore < def.MaxAfterCutScore;

        private static CutScoreComponents CalculateGoodCutScore(NoteEvent note, NoteScoreDefinition def) {
            int before = ClampInt(
                RoundJs(LerpUnclamped(def.MinBeforeCutScore, def.MaxBeforeCutScore, note.BeforeCutRating)),
                def.MinBeforeCutScore,
                def.MaxBeforeCutScore);
            int after = ClampInt(
                RoundJs(LerpUnclamped(def.MinAfterCutScore, def.MaxAfterCutScore, note.AfterCutRating)),
                def.MinAfterCutScore,
                def.MaxAfterCutScore);
            int acc = def.FixedCutScore > 0
                ? def.FixedCutScore
                : CalculateCenterAccuracyScore(note, def);
            return new CutScoreComponents(before, after, acc);
        }

        private static int CalculateCenterAccuracyScore(NoteEvent note, NoteScoreDefinition def) {
            double ratio = Math.Max(0d, Math.Min(1d, note.CutDistanceToCenter / 0.3d));
            return RoundJs(def.MaxCenterDistanceCutScore * (1d - ratio));
        }

        private static int CalculateNoteScore(NoteEvent note, bool pre140) {
            switch (note.EventType) {
                case NoteEventType.GoodCut:
                    return CalculateGoodCutScore(note, GetScoreDefinition(note.NoteID.ScoringType, pre140)).Total;
                case NoteEventType.BadCut:
                    return -2;
                case NoteEventType.Miss:
                    return -3;
                case NoteEventType.Bomb:
                    return -4;
                default:
                    return -1;
            }
        }

        private static bool DetectPoodle(List<NoteEvent> notes, bool pre140) {
            var seen = new Dictionary<(int Layer, int Index, int Color, int Dir, int Scoring), float>();
            for (int i = 0; i < notes.Count; i++) {
                NoteEvent n = notes[i];
                int st = n.NoteID.ScoringType ?? (int)ScoringType_1_40.Normal;
                if (IsChainLink(st, pre140)) {
                    continue;
                }

                var key = (n.NoteID.LineLayer, n.NoteID.LineIndex, n.NoteID.ColorType, n.NoteID.CutDirection, st);
                if (seen.TryGetValue(key, out float prevTime) && Math.Abs(n.Time - prevTime) < 0.01f) {
                    return true;
                }
                seen[key] = n.Time;
            }

            return false;
        }

        private static int GetLaneSummaryGroup(int lineIndex, int saberType) {
            if (saberType == 0 && lineIndex >= 2) {
                return SummaryCrossovers;
            }
            if (saberType == 1 && lineIndex <= 1) {
                return SummaryCrossovers;
            }
            if (lineIndex == 1 || lineIndex == 2) {
                return SummaryMidlanes;
            }
            return SummaryOuterlanes;
        }

        private static int GetParitySummaryGroup(NoteEvent note, List<VRPoseGroup> poses) {
            VRPoseGroup? pose = NearestPose(poses, note.Time);
            if (!pose.HasValue) {
                return note.CutNormal.X < 0f ? SummaryForehands : SummaryBackhands;
            }

            VRPose controller = note.SaberType == 0 ? pose.Value.Left : pose.Value.Right;
            VRRotation q = controller.Rotation;
            double upX = 2d * (q.X * q.Y - q.W * q.Z);
            double upY = 1d - 2d * (q.X * q.X + q.Z * q.Z);
            double upZ = 2d * (q.Y * q.Z + q.W * q.X);

            double dot = upX * note.CutNormal.X + upY * note.CutNormal.Y + upZ * note.CutNormal.Z;
            return dot > 0d ? SummaryForehands : SummaryBackhands;
        }

        private static double SaberHitOffset(NoteEvent note, VRPoseGroup pose) {
            VRPose controller = note.SaberType == 0 ? pose.Left : pose.Right;
            VRRotation q = controller.Rotation;
            double fwdX = 2d * (q.X * q.Z + q.W * q.Y);
            double fwdY = 2d * (q.Y * q.Z - q.W * q.X);
            double fwdZ = 1d - 2d * (q.X * q.X + q.Y * q.Y);

            double dx = note.CutPoint.X - controller.Position.X;
            double dy = note.CutPoint.Y - controller.Position.Y;
            double dz = note.CutPoint.Z - controller.Position.Z;
            double projection = dx * fwdX + dy * fwdY + dz * fwdZ;
            return Math.Max(0d, Math.Min(1d, projection / SaberLength));
        }

        private static VRPoseGroup? NearestPose(List<VRPoseGroup> poses, float time) {
            if (poses.Count == 0) {
                return null;
            }

            int lo = 0;
            int hi = poses.Count - 1;
            while (lo < hi) {
                int mid = (lo + hi) >> 1;
                if (poses[mid].Time < time) {
                    lo = mid + 1;
                } else {
                    hi = mid;
                }
            }

            if (lo > 0 && Math.Abs(poses[lo - 1].Time - time) < Math.Abs(poses[lo].Time - time)) {
                lo--;
            }

            return poses[lo];
        }

        private static int MainGridIndex(int lineLayer, int lineIndex) => Math.Max(0, Math.Min(11, (2 - lineLayer) * 4 + lineIndex));

        private static double CutAngleRadians(NoteEvent note) => Math.Atan2(note.CutNormal.X, -note.CutNormal.Y) + Math.PI;

        private static double SignedCutOffset(NoteEvent note) {
            if (!note.NotePosition.HasValue) {
                return note.CutDistanceToCenter;
            }

            VRPosition position = note.NotePosition.Value;
            double cutSide =
                note.CutNormal.X * (note.CutPoint.X - position.X) +
                note.CutNormal.Y * (note.CutPoint.Y - position.Y) +
                note.CutNormal.Z * (note.CutPoint.Z - position.Z);
            return cutSide > 0d ? -note.CutDistanceToCenter : note.CutDistanceToCenter;
        }

        private static ScoreStatsResponseGridCutDetailsGridItemLeftItem FinishLeftDirectional(DirectionalGridCutAccumulator acc) {
            if (acc.Count == 0) {
                return new ScoreStatsResponseGridCutDetailsGridItemLeftItem {
                    AvgCutScore = new List<double> { 0d, 0d, 0d }
                };
            }

            double angle = Math.Atan2(acc.AngleY, acc.AngleX) * 180d / Math.PI;
            return new ScoreStatsResponseGridCutDetailsGridItemLeftItem {
                Count = acc.Count,
                AvgScore = acc.Score / acc.Count,
                AvgCutAngle = (angle + 360d) % 360d,
                AvgCutOffset = acc.Offset / acc.Count,
                AvgCutScore = new List<double> { acc.Before / acc.Count, acc.After / acc.Count, acc.Accuracy / acc.Count }
            };
        }

        private static ScoreStatsResponseGridCutDetailsGridItemRightItem FinishRightDirectional(DirectionalGridCutAccumulator acc) {
            if (acc.Count == 0) {
                return new ScoreStatsResponseGridCutDetailsGridItemRightItem {
                    AvgCutScore = new List<double> { 0d, 0d, 0d }
                };
            }

            double angle = Math.Atan2(acc.AngleY, acc.AngleX) * 180d / Math.PI;
            return new ScoreStatsResponseGridCutDetailsGridItemRightItem {
                Count = acc.Count,
                AvgScore = acc.Score / acc.Count,
                AvgCutAngle = (angle + 360d) % 360d,
                AvgCutOffset = acc.Offset / acc.Count,
                AvgCutScore = new List<double> { acc.Before / acc.Count, acc.After / acc.Count, acc.Accuracy / acc.Count }
            };
        }

        private static double DistanceWeight(double distance, double bellWidth) {
            double divider = -(2d * Math.Pow(bellWidth, WeightSteepness));
            double sqr = distance * distance;
            return Math.Exp(Math.Pow(sqr, WeightSteepness / 2d) / divider);
        }

        private static double? StandardDeviation(List<double> values, double mean) {
            if (values.Count == 0) {
                return null;
            }

            double sqrSum = 0d;
            for (int i = 0; i < values.Count; i++) {
                double d = values[i] - mean;
                sqrSum += d * d;
            }
            return Math.Sqrt(sqrSum / values.Count);
        }

        private static double Average<T>(List<T> items, Func<T, double> selector) {
            if (items.Count == 0) {
                return 0d;
            }

            double sum = 0d;
            for (int i = 0; i < items.Count; i++) {
                sum += selector(items[i]);
            }
            return sum / items.Count;
        }

        private static double LerpUnclamped(double a, double b, double t) => a + (b - a) * t;

        private static int RoundJs(double value) => (int)Math.Floor(value + 0.5d);

        private static int ClampInt(int value, int min, int max) => value < min ? min : (value > max ? max : value);

        private sealed class MultiplierCounter {
            internal int Multiplier { get; private set; } = 1;
            private int _progress;
            private int _maxProgress = 2;

            internal void Increase() {
                if (Multiplier >= 8) {
                    return;
                }

                _progress++;
                if (_progress >= _maxProgress) {
                    Multiplier *= 2;
                    _progress = 0;
                    _maxProgress = Multiplier * 2;
                }
            }

            internal void Decrease() {
                _progress = 0;
                if (Multiplier > 1) {
                    Multiplier /= 2;
                    _maxProgress = Multiplier * 2;
                }
            }
        }

        private readonly struct NoteScoreDefinition {
            internal readonly int MaxCenterDistanceCutScore;
            internal readonly int MinBeforeCutScore;
            internal readonly int MaxBeforeCutScore;
            internal readonly int MinAfterCutScore;
            internal readonly int MaxAfterCutScore;
            internal readonly int FixedCutScore;
            internal readonly int MaxPossibleScore;

            internal NoteScoreDefinition(int maxCenter, int minBefore, int maxBefore, int minAfter, int maxAfter, int fixedScore) {
                MaxCenterDistanceCutScore = maxCenter;
                MinBeforeCutScore = minBefore;
                MaxBeforeCutScore = maxBefore;
                MinAfterCutScore = minAfter;
                MaxAfterCutScore = maxAfter;
                FixedCutScore = fixedScore;
                MaxPossibleScore = fixedScore + maxCenter + maxBefore + maxAfter;
            }
        }

        private readonly struct CutScoreComponents {
            internal readonly int Before;
            internal readonly int After;
            internal readonly int Acc;
            internal readonly int Total;

            internal CutScoreComponents(int before, int after, int acc) {
                Before = before;
                After = after;
                Acc = acc;
                Total = before + after + acc;
            }
        }

        private struct NoteStruct {
            internal int Score;
            internal float Time;
            internal bool IsBlock;
            internal int ScoringType;
            internal double Accuracy;
            internal int TotalScore;
            internal int MaxScore;
            internal int Combo;
            internal double Energy;
        }

        private readonly struct SimulationResult {
            internal readonly List<NoteStruct> Structs;
            internal readonly int MaxCombo;
            internal readonly double? Max115Streak;
            internal readonly double FcAcc;

            internal SimulationResult(List<NoteStruct> structs, int maxCombo, double? max115Streak, double fcAcc) {
                Structs = structs;
                MaxCombo = maxCombo;
                Max115Streak = max115Streak;
                FcAcc = fcAcc;
            }
        }

        private sealed class DirectionalGridCutAccumulator {
            internal int Count;
            internal double Score;
            internal double Before;
            internal double After;
            internal double Accuracy;
            internal double AngleX;
            internal double AngleY;
            internal double Offset;
        }

        private sealed class GridCellAccumulator {
            internal int Count;
            internal double Score;
            internal readonly DirectionalGridCutAccumulator[] Left = CreateDirectionals();
            internal readonly DirectionalGridCutAccumulator[] Right = CreateDirectionals();

            private static DirectionalGridCutAccumulator[] CreateDirectionals() {
                var arr = new DirectionalGridCutAccumulator[9];
                for (int i = 0; i < 9; i++) {
                    arr[i] = new DirectionalGridCutAccumulator();
                }
                return arr;
            }
        }
    }
}
