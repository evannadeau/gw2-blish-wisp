using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Wisp.Models.Markers;
using Wisp.Models.Persistence;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class DismissedPinServiceTests
    {
        private const int Id = 335;

        private static readonly RoutePiece Trail = MakeTrail(0);
        private static readonly RoutePiece OtherTrail = MakeTrail(500);
        private static readonly RoutePiece Pin = new RoutePiece(new AchievementObjective { MapId = 50, Bit = -1, X = 9000, Y = 4, Z = 7 });

        // At one height, like most: X and the third field alone don't tell two trails apart.
        private static RoutePiece MakeTrail(float y)
        {
            var piece = new RoutePiece(new AchievementObjective { MapId = 50, Bit = -1, IsTrail = true, X = 0, Y = y, Z = 9 });

            for (var i = 1; i < 40; i++)
            {
                piece.Add(new AchievementObjective { MapId = 50, Bit = -1, IsTrail = true, X = i * 25, Y = y, Z = 9 });
            }

            return piece;
        }

        private static DismissedPinService Service(Dictionary<int, List<DismissedPin>> saved = null, Func<int, bool> stepCounts = null)
        {
            var service = new DismissedPinService(_ => { }, _ => { }, (_, step) => stepCounts?.Invoke(step) ?? true);
            service.Load(saved);
            return service;
        }

        private static void Drop(DismissedPinService service, int? step, params RoutePiece[] pieces)
            => service.Dismiss(Id, DismissedPinService.Entries(pieces, step));

        private static bool IsGone(DismissedPinService service, RoutePiece piece)
            => piece.IsTrail ? service.IsTrailDropped(Id, piece) : service.IsDismissed(Id, piece.Points[0]);

        [Fact]
        public void ATrailIsDroppedAsAWholeAndUndoBringsItBack()
        {
            var service = Service();
            Drop(service, null, Trail);

            Assert.True(IsGone(service, Trail));
            Assert.False(IsGone(service, OtherTrail));
            Assert.False(service.IsTrailDropped(99, Trail));
            Assert.Equal(1, service.Count(Id));

            Assert.True(service.UndoLast(Id));
            Assert.False(IsGone(service, Trail));
            Assert.Equal(0, service.Count(Id));
            Assert.False(service.UndoLast(Id));
        }

        [Fact]
        public void WhatOneClickDroppedComesBackWithOneUndo()
        {
            var service = Service();
            Drop(service, null, OtherTrail);
            Drop(service, 6, Trail, Pin);

            Assert.Equal(2, service.Count(Id));
            Assert.True(service.UndoLast(Id));
            Assert.False(IsGone(service, Trail));
            Assert.False(IsGone(service, Pin));
            Assert.True(IsGone(service, OtherTrail));
            Assert.Equal(1, service.Count(Id));
        }

        [Fact]
        public void UntickingBringsBackOnlyThatStepsTrail()
        {
            var service = Service();
            Drop(service, 6, Trail);
            Drop(service, null, Pin);
            Drop(service, 2, OtherTrail);

            Assert.Equal(new[] { true, false }, new[] { 6, 5 }.Select(s => service.ForStep(Id, s).Count > 0));
            Assert.True(service.UndoStep(Id, 6));
            Assert.False(service.UndoStep(Id, 6));
            Assert.False(IsGone(service, Trail));
            Assert.True(IsGone(service, Pin));
            Assert.True(IsGone(service, OtherTrail));
            Assert.Empty(service.ForStep(Id, 6));
            Assert.Equal(2, service.Count(Id));
        }

        // A finished step that leads to a second trail: right-clicked there too.
        [Fact]
        public void AStepCanHaveMoreThanOneAndUndoTakesTheLast()
        {
            var service = Service();
            Drop(service, 6, Trail);
            Drop(service, 6, OtherTrail);

            Assert.Equal(2, service.ForStep(Id, 6).Count);
            Assert.True(service.UndoLast(Id));
            Assert.True(IsGone(service, Trail));
            Assert.False(IsGone(service, OtherTrail));
        }

        [Fact]
        public void ADroppedTrailIsNoMarkerAtItsPoint()
        {
            var service = Service();
            Drop(service, null, Trail);
            var point = Trail.Points[0];

            Assert.False(service.IsDismissed(Id, new AchievementObjective { MapId = 50, Bit = -1, X = point.X, Y = 300, Z = point.Z }));
        }

        private static RoutePiece Line(params float[] at)
        {
            var points = at.Select((x, i) => new AchievementObjective { MapId = 50, Bit = -1, IsTrail = true, X = x, Y = i == 1 ? 40 : 0, Z = 9 }).ToList();
            var piece = new RoutePiece(points[0]);
            points.Skip(1).ToList().ForEach(piece.Add);
            return piece;
        }

        // Trails that start at one spot, cross, or go another way to the same end. In a real install 370 pairs share a start.
        [Fact]
        public void ATrailThatSharesAPointStays()
        {
            var service = Service();
            var trail = Line(0, 50, 100);
            Drop(service, null, trail);

            Assert.True(IsGone(service, Line(0, 50, 100)));
            Assert.False(IsGone(service, Line(0, 50, 200)));
            Assert.False(IsGone(service, Line(-100, 0, 100)));
            Assert.False(IsGone(service, Line(0, 400, 100)));
            Assert.Equal(new[] { true, false }, new[] { trail, Line(0, 50, 200) }.Select(t => DismissedPinService.Matches(service.ForStep(Id, null).Single(), t)));
        }

        // A daily after the reset, another account, a step unticked: open again, so led to again. Once it's done the mark counts again.
        [Fact]
        public void WhatWasDroppedForAStepCountsOnlyWhileTheStepIsDone()
        {
            var done = new HashSet<int> { 6 };
            var service = Service(stepCounts: done.Contains);
            Drop(service, null, OtherTrail);
            Drop(service, 6, Trail, Pin);
            Assert.Equal((true, true, 2), (IsGone(service, Trail), IsGone(service, Pin), service.Count(Id)));

            done.Clear();
            Assert.Equal((false, false, 1), (IsGone(service, Trail), IsGone(service, Pin), service.Count(Id)));
            Assert.True(IsGone(service, OtherTrail));

            done.Add(6);
            Assert.Equal((true, true, 2), (IsGone(service, Trail), IsGone(service, Pin), service.Count(Id)));
        }

        // Undo does what can be seen.
        [Fact]
        public void UndoPassesOverWhatDoesNotCount()
        {
            var service = Service(stepCounts: _ => false);
            Drop(service, null, OtherTrail);
            Drop(service, 6, Trail, Pin);

            Assert.True(service.UndoLast(Id));
            Assert.False(IsGone(service, OtherTrail));
            Assert.False(service.UndoLast(Id));
            Assert.Equal(2, service.ForStep(Id, 6).Count);
        }

        [Fact]
        public void EveryChangeIsSaid()
        {
            var service = Service();
            var changes = 0;
            service.Changed += () => changes++;

            Drop(service, 1, Trail);
            service.Dismiss(Id, new DismissedPin[0]);
            _ = service.UndoStep(Id, 2);
            _ = service.UndoStep(Id, 1);
            _ = service.UndoLast(Id);

            Assert.Equal(2, changes);
        }

        // As 0.33.1 wrote it: every dismissal is one point, also of a trail, and Undo takes them one at a time.
        [Fact]
        public void WhatAnOlderVersionSavedWorksAsItDid()
        {
            var service = Service(JsonSerializer.Deserialize<Storage>("{\"DismissedPins\":{\"335\":[{\"MapId\":50,\"X\":25,\"Z\":9},{\"MapId\":50,\"X\":9000.4,\"Z\":7}]}}").DismissedPins);

            Assert.Equal(2, service.Count(Id));
            Assert.True(service.IsDismissed(Id, Trail.Points[1]));
            Assert.False(service.IsDismissed(Id, Trail.Points[2]));
            Assert.False(IsGone(service, Trail));
            Assert.True(IsGone(service, Pin));
            Assert.True(service.UndoLast(Id));
            Assert.False(IsGone(service, Pin));
            Assert.Equal(1, service.Count(Id));
        }

        [Fact]
        public void ASavedDropIsReadBack()
        {
            var before = Service();
            Drop(before, 6, Trail, Pin);
            var after = Service(JsonSerializer.Deserialize<Storage>(JsonSerializer.Serialize(new Storage { DismissedPins = before.Snapshot() })).DismissedPins);

            Assert.True(IsGone(after, Trail));
            Assert.Equal(2, after.ForStep(Id, 6).Count);
            Assert.Equal(1, after.Count(Id));
        }

        // What 0.33.1 knows of the file.
        private class OldStorage
        {
            public Dictionary<int, List<OldPin>> DismissedPins { get; set; }
        }

        private class OldPin
        {
            public int MapId { get; set; }

            public float X { get; set; }

            public float Z { get; set; }
        }

        [Fact]
        public void AnOlderVersionReadsIt()
        {
            var service = Service();
            Drop(service, 6, Trail, Pin);
            var old = JsonSerializer.Deserialize<OldStorage>(JsonSerializer.Serialize(new Storage { DismissedPins = service.Snapshot() })).DismissedPins[Id];
            var point = Trail.Points[0];

            Assert.Equal(new[] { (50, point.X, point.Z), (50, 9000f, 7f) }, old.Select(p => (p.MapId, p.X, p.Z)));
        }
    }
}
