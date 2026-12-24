using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models.Persistence;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public sealed class PathingProfileStoreTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "wisp-profiles-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> log = new List<string>();
        private readonly PathingProfileStore store;

        public PathingProfileStoreTests() => this.store = new PathingProfileStore(() => this.folder, this.log.Add);

        public void Dispose()
        {
            if (Directory.Exists(this.folder))
            {
                Directory.Delete(this.folder, true);
            }
        }

        private static PathingChoices Choices(string name)
        {
            var choices = new PathingChoices { Name = name, Hidden = new PathingSnapshot() };
            choices.States["a"] = true;
            choices.States["a.b"] = false;
            _ = choices.Hidden.WasOn.Add("a.b");
            return choices;
        }

        private string At(string file) => Path.Combine(this.folder, file);

        [Fact]
        public void NothingSavedIsMissing_AndMakesNoFolder()
        {
            Assert.Equal(StoreRead.Missing, this.store.LoadIndex(out var index));
            Assert.Null(index);
            Assert.False(Directory.Exists(this.folder));
        }

        [Fact]
        public void ProfilesAndLayersComeBack()
        {
            Assert.True(this.store.Save("p1", null, Choices("Main")));
            Assert.True(this.store.Save("p1", "c1", new PathingChoices { Name = "Ann" }));

            Assert.Equal(StoreRead.Found, this.store.Load("p1", null, out var profile));
            Assert.Equal("Main", profile.Name);
            Assert.True(profile.States["A"]);
            Assert.False(profile.States["a.b"]);
            Assert.Equal(new[] { "a.b" }, profile.Hidden.WasOn);

            Assert.Equal(StoreRead.Found, this.store.Load("p1", "c1", out var layer));
            Assert.Empty(layer.States);
            Assert.Null(layer.Hidden);

            Assert.True(this.store.Delete("p1", "c1"));
            Assert.Equal(StoreRead.Missing, this.store.Load("p1", "c1", out _));
        }

        [Fact]
        public void TheIndexComesBack()
        {
            var index = new PathingProfileIndex { Live = "p1", PerCharacter = true, LiveCharacter = "Ann", NewCharacters = "p1", Applying = true };
            index.Profiles.Add(new PathingProfileEntry { Id = "p1", Name = "Main" });
            index.CharacterOf("Ann").Profile = "p1";
            Assert.True(this.store.SaveIndex(index));

            Assert.Equal(StoreRead.Found, this.store.LoadIndex(out var back));
            Assert.Equal("Main", back.Find(back.Live).Name);
            Assert.True(back.PerCharacter && back.Applying);
            Assert.Equal("Ann", back.LiveCharacter);
            Assert.Equal(index.Characters["Ann"].Id, back.Characters["Ann"].Id);
        }

        [Fact]
        public void ABrokenFileIsKeptAside()
        {
            Assert.True(this.store.Save("p1", null, Choices("Main")));
            File.WriteAllText(this.At("p1.json.gz"), "not a profile");
            Assert.Equal(StoreRead.Unreadable, this.store.Load("p1", null, out _));
            Assert.Equal("not a profile", File.ReadAllText(this.At("p1.json.gz.bak")));
            Assert.Equal(StoreRead.Missing, this.store.Load("p1", null, out _));
        }

        [Fact]
        public void AHalfWrittenProfileIsNoProfile()
        {
            Assert.True(this.store.Save("p1", null, Choices("Main")));
            var bytes = File.ReadAllBytes(this.At("p1.json.gz"));
            File.WriteAllBytes(this.At("p1.json.gz"), bytes.Take(bytes.Length / 2).ToArray());
            Assert.Equal(StoreRead.Unreadable, this.store.Load("p1", null, out _));
        }

        [Fact]
        public void AWriteCutOffBeforeTheMoveIsFinished()
        {
            Assert.True(this.store.Save("p1", null, Choices("Main")));
            File.Move(this.At("p1.json.gz"), this.At("p1.json.gz.tmp"));
            Assert.Equal(StoreRead.Found, this.store.Load("p1", null, out _));
        }

        [Fact]
        public void AFileInUseIsNeitherMissingNorBroken()
        {
            Assert.True(this.store.Save("p1", null, Choices("Main")));
            using (new FileStream(this.At("p1.json.gz"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Equal(StoreRead.Failed, this.store.Load("p1", null, out _));
            }

            Assert.Equal(StoreRead.Found, this.store.Load("p1", null, out _));
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("")]
        [InlineData("null")]
        [InlineData(null)]
        public void ALostIndexIsPutTogetherFromTheProfiles(string content)
        {
            Assert.True(this.store.Save("p1", null, Choices("Main")));
            Assert.True(this.store.Save("p2", null, Choices("Main")));
            Assert.True(this.store.Save("p1", "c1", Choices("Ann")));

            if (content != null)
            {
                File.WriteAllText(this.At("index.json"), content);
            }

            Assert.Equal(StoreRead.Unreadable, this.store.LoadIndex(out var index));
            Assert.Equal(new[] { "Main", "Main 2", "On now" }, index.Profiles.Select(p => p.Name));
            Assert.Equal("On now", index.Find(index.Live).Name);
            Assert.Equal("c1", index.Characters["Ann"].Id);
            Assert.Null(index.Characters["Ann"].Profile);
            Assert.DoesNotContain(this.log, l => l.Contains("Ann"));
        }
    }
}
