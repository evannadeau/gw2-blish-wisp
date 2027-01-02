using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // The fakes answer at once unless a test holds them back, so everything runs on the test's own thread.
    public class MapLoaderTests
    {
        private sealed class Api
        {
            public readonly List<int> Asked = new List<int>();
            public readonly Queue<Func<Task<bool>>> Answers = new Queue<Func<Task<bool>>>();

            public Task<bool> Ask(int mapId)
            {
                this.Asked.Add(mapId);
                return this.Answers.Count > 0 ? this.Answers.Dequeue()() : Task.FromResult(true);
            }

            public Api Fails(int times = 1)
            {
                for (var i = 0; i < times; i++)
                {
                    this.Answers.Enqueue(() => Task.FromException<bool>(new InvalidOperationException("the API is down")));
                }

                return this;
            }

            public Api NotThere()
            {
                this.Answers.Enqueue(() => Task.FromResult(false));
                return this;
            }

            public TaskCompletionSource<bool> Held()
            {
                var answer = new TaskCompletionSource<bool>();
                this.Answers.Enqueue(() => answer.Task);
                return answer;
            }
        }

        private readonly Api maps = new Api();
        private readonly Api floors = new Api();
        private readonly List<(TimeSpan Time, TaskCompletionSource<bool> Over)> waits = new List<(TimeSpan, TaskCompletionSource<bool>)>();
        private readonly List<string> warnings = new List<string>();
        private readonly List<int> changes = new List<int>();
        private readonly MapLoader loader;

        public MapLoaderTests()
        {
            // With xUnit's own, what follows an answer would run on another thread.
            SynchronizationContext.SetSynchronizationContext(null);
            this.loader = new MapLoader(this.maps.Ask, this.floors.Ask, this.Wait, (ex, m) => this.warnings.Add(m), _ => { });
            this.loader.Changed += () => this.changes.Add(this.loader.MapId);
        }

        private Task Wait(TimeSpan time, CancellationToken token)
        {
            var over = new TaskCompletionSource<bool>();
            _ = token.Register(() => over.TrySetCanceled());
            this.waits.Add((time, over));
            return over.Task;
        }

        private void WaitIsOver() => this.waits.Last().Over.SetResult(true);

        [Fact]
        public void AMapThatComesInAtOnceIsToldOnce()
        {
            this.loader.Enter(15);
            Assert.Equal(new[] { 15 }, this.changes);
            Assert.Equal((1, 1), (this.maps.Asked.Count, this.floors.Asked.Count));
            Assert.Empty(this.waits);
            Assert.Empty(this.warnings);
        }

        [Fact]
        public void AFailedMapIsAskedForAgain_After10And30SecondsAndThenEveryMinute()
        {
            _ = this.maps.Fails(5);
            this.loader.Enter(15);

            // Told without a name, so nothing goes on showing the map before it.
            Assert.Equal(new[] { 15 }, this.changes);

            for (var i = 0; i < 5; i++)
            {
                Assert.Empty(this.floors.Asked);
                this.WaitIsOver();
            }

            Assert.Equal(new[] { 10, 30, 60, 60, 60 }, this.waits.Select(w => (int)w.Time.TotalSeconds));
            Assert.Equal(6, this.maps.Asked.Count);
            Assert.Single(this.floors.Asked);
            Assert.Equal(new[] { 15, 15 }, this.changes);
            Assert.Single(this.warnings);
        }

        [Fact]
        public void FailedWaypointsAreAskedForAgain_WithoutTheMap()
        {
            _ = this.floors.Fails(2);
            this.loader.Enter(15);
            Assert.Equal(new[] { 15 }, this.changes);
            this.WaitIsOver();
            Assert.Equal(new[] { 15 }, this.changes);
            this.WaitIsOver();

            Assert.Equal(new[] { 10, 30 }, this.waits.Select(w => (int)w.Time.TotalSeconds));
            Assert.Equal((1, 3), (this.maps.Asked.Count, this.floors.Asked.Count));
            Assert.Equal(new[] { 15, 15 }, this.changes); // the Here list was made without the areas
            Assert.Single(this.warnings);
        }

        // The API gives 404 for things that exist, sometimes for hours (gw2-api/issues#141).
        [Fact]
        public void AMapThatIsNotFoundIsAskedForAgainEvery5Minutes()
        {
            _ = this.maps.NotThere().NotThere();
            this.loader.Enter(15);
            Assert.Equal(new[] { 15 }, this.changes);
            this.WaitIsOver();
            Assert.Empty(this.floors.Asked);
            this.WaitIsOver();

            Assert.Equal(new[] { 300, 300 }, this.waits.Select(w => (int)w.Time.TotalSeconds));
            Assert.Single(this.floors.Asked);
            Assert.Equal(new[] { 15, 15 }, this.changes);
            Assert.Single(this.warnings);
        }

        [Fact]
        public void WaypointsThatAreNotFoundAreAskedForAgain_After5MinutesAndAtTheNextVisit()
        {
            _ = this.floors.NotThere();
            this.loader.Enter(15);
            this.WaitIsOver();
            Assert.Equal(300, this.waits.Single().Time.TotalSeconds);
            Assert.Equal(2, this.floors.Asked.Count);
            Assert.Equal(new[] { 15, 15 }, this.changes);

            _ = this.floors.NotThere();
            this.loader.Enter(16);
            this.loader.Enter(17);
            this.loader.Enter(16);
            Assert.Equal(new[] { 15, 15, 16, 17, 16 }, this.floors.Asked);
        }

        [Fact]
        public void ANotFoundDoesntChangeTheWaitsAfterAFailure()
        {
            _ = this.maps.Fails().NotThere().Fails(2);
            this.loader.Enter(15);
            for (var i = 0; i < 4; i++)
            {
                this.WaitIsOver();
            }

            Assert.Equal(new[] { 10, 300, 30, 60 }, this.waits.Select(w => (int)w.Time.TotalSeconds));
            Assert.Equal(new[] { 15, 15 }, this.changes);
            Assert.Single(this.warnings);
        }

        [Fact]
        public void CharacterSelectIsNoMap()
        {
            this.loader.Enter(0);
            Assert.Equal(new[] { 0 }, this.changes);
            Assert.Empty(this.maps.Asked);
            Assert.Empty(this.waits);
        }

        [Fact]
        public void LeavingTheMapEndsTheWait_AndComingBackAsksAtOnce()
        {
            _ = this.maps.Fails();
            this.loader.Enter(15);
            this.loader.Enter(16);
            Assert.True(this.waits.Single().Over.Task.IsCanceled);
            Assert.Equal(new[] { 15, 16 }, this.maps.Asked);

            this.loader.Enter(15);
            Assert.Equal(new[] { 15, 16, 15 }, this.maps.Asked);
            Assert.Equal(new[] { 15, 16, 15 }, this.changes);
            Assert.Single(this.waits);
        }

        [Fact]
        public void AnAnswerForTheMapBeforeIsntTold()
        {
            var late = this.maps.Held();
            this.loader.Enter(15);
            this.loader.Enter(16);
            late.SetResult(true);
            Assert.Equal(new[] { 16 }, this.changes);
            Assert.Equal(new[] { 16 }, this.floors.Asked);
        }

        [Fact]
        public void AFailureForTheMapBeforeStartsNoWait()
        {
            var late = this.maps.Held();
            this.loader.Enter(15);
            this.loader.Enter(16);
            late.SetException(new InvalidOperationException());
            Assert.Empty(this.waits);
            Assert.Equal(new[] { 16 }, this.changes);
        }

        // Blish can tell of a map that Wisp already asked for at its start, and a player can be back before the answer is.
        [Fact]
        public void TwoCallsForOneMapAreOneRequestAndOneChange()
        {
            var answer = this.maps.Held();
            this.loader.Enter(15);
            this.loader.Enter(15);
            answer.SetResult(true);

            // Two wait for the one answer, and .NET runs only one of them on this thread.
            Assert.True(SpinWait.SpinUntil(() => this.changes.Count > 0, 10000));
            Assert.Single(this.maps.Asked);
            Assert.Single(this.floors.Asked);
            Assert.Equal(new[] { 15 }, this.changes);
        }

        [Fact]
        public void NothingHappensAfterDispose()
        {
            _ = this.maps.Fails();
            this.loader.Enter(15);
            this.loader.Dispose();
            Assert.True(this.waits.Single().Over.Task.IsCanceled);
            this.loader.Enter(16);
            Assert.Equal(new[] { 15 }, this.maps.Asked);

            var api = new Api();
            var answer = api.Held();
            var told = 0;
            var second = new MapLoader(api.Ask, api.Ask, this.Wait, (ex, m) => { }, _ => { });
            second.Changed += () => told++;
            second.Enter(15);
            second.Dispose();
            answer.SetException(new InvalidOperationException());
            Assert.Equal((0, 1, 1), (told, api.Asked.Count, this.waits.Count));
        }

        [Fact]
        public void AListenerThatFailsDoesntStopTheWaypoints()
        {
            this.loader.Changed += () => throw new InvalidOperationException();
            _ = this.floors.Fails();
            this.loader.Enter(15);
            this.WaitIsOver();
            Assert.Equal(2, this.floors.Asked.Count);
        }

        [Fact]
        public async Task EveryFloorIsTried_TheMapsOwnFirst()
        {
            var asked = new List<int>();
            Task<bool> Ask(int floor)
            {
                asked.Add(floor);
                return Task.FromResult(floor == 3);
            }

            Assert.True(await new FloorLadder(1, new[] { 0, 1, 3, 5 }).ClimbAsync(Ask));
            Assert.Equal(new[] { 1, 0, 3 }, asked);
        }

        [Fact]
        public async Task OnNoFloor_TheNextTryAsksThemAllAgain()
        {
            var asked = new List<int>();
            var down = true;
            Task<bool> Ask(int floor)
            {
                asked.Add(floor);
                return Task.FromResult(!down && floor == 0);
            }

            var ladder = new FloorLadder(1, new[] { 0, 1 });
            Assert.False(await ladder.ClimbAsync(Ask));
            Assert.Equal(new[] { 1, 0 }, asked);
            down = false;
            Assert.True(await ladder.ClimbAsync(Ask));
            Assert.Equal(new[] { 1, 0, 1, 0 }, asked);
        }

        // With the API down that's one request at a time, however many floors a map has.
        [Fact]
        public async Task AFailedRequestEndsTheTry_AndTheNextOneStartsAtAnotherFloor()
        {
            var asked = new List<int>();
            Task<bool> Ask(int floor)
            {
                asked.Add(floor);
                return floor == 1 ? Task.FromResult(false) : asked.Count < 4 ? Task.FromException<bool>(new InvalidOperationException()) : Task.FromResult(true);
            }

            var ladder = new FloorLadder(1, new[] { 0, 1, 2 });
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ladder.ClimbAsync(Ask));
            Assert.Equal(new[] { 1, 0 }, asked);
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ladder.ClimbAsync(Ask));
            Assert.Equal(new[] { 1, 0, 2 }, asked);
            Assert.True(await ladder.ClimbAsync(Ask));
            Assert.Equal(new[] { 1, 0, 2, 1, 0 }, asked);
        }
    }
}
