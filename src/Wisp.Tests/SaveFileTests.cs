using System;
using System.Collections.Generic;
using System.IO;
using Wisp.Models.Persistence;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public sealed class SaveFileTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "wisp-save-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> warnings = new List<string>();

        private string SavePath => Path.Combine(this.folder, "save.json");

        public void Dispose()
        {
            if (Directory.Exists(this.folder))
            {
                Directory.Delete(this.folder, recursive: true);
            }
        }

        private SaveFile<Storage> Open() => new SaveFile<Storage>(this.SavePath, (ex, line) => this.warnings.Add(line), TimeSpan.FromMilliseconds(1));

        private static Storage With(params int[] tracked)
        {
            var storage = new Storage();
            storage.TrackedAchievements.AddRange(tracked);
            return storage;
        }

        [Fact]
        public void WithoutAFileItsNew()
        {
            Assert.Equal(SaveFileState.New, this.Open().Read().State);
            Assert.Empty(this.warnings);
        }

        [Fact]
        public void WhatWasWrittenIsRead()
        {
            this.Open().Write(With(1, 2));
            this.Open().Write(With(3));
            var (state, value) = this.Open().Read();
            Assert.Equal(SaveFileState.Read, state);
            Assert.Equal(new[] { 3 }, value.TrackedAchievements);
            Assert.False(File.Exists(this.SavePath + ".tmp"));
        }

        [Theory]
        [InlineData("{\"TrackedAchievements\":[1,2")]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("\0\0\0\0")]
        public void ADamagedFileGivesTheSaveBeforeIt(string damage)
        {
            this.Open().Write(With(1, 2));
            this.Open().Write(With(1, 2, 3));
            File.WriteAllText(this.SavePath, damage);

            var file = this.Open();
            var (state, value) = file.Read();
            Assert.Equal(SaveFileState.ReadBackup, state);
            Assert.Equal(new[] { 1, 2 }, value.TrackedAchievements);
            Assert.Equal(damage, File.ReadAllText(file.BadPath));

            // The damaged one doesn't take the good backup's place.
            file.Write(With(4));
            File.WriteAllText(this.SavePath, damage);
            Assert.Equal(new[] { 1, 2 }, this.Open().Read().Value.TrackedAchievements);
        }

        [Fact]
        public void DamagedWithoutABackupSaysSo()
        {
            Directory.CreateDirectory(this.folder);
            File.WriteAllText(this.SavePath, "{");
            Assert.Equal((SaveFileState.Damaged, null), this.Open().Read());
            Assert.True(File.Exists(this.SavePath + ".bad"));
        }

        [Fact]
        public void AFileInUseIsNotDamaged()
        {
            this.Open().Write(With(1));

            using (new FileStream(this.SavePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Equal(SaveFileState.Unreadable, this.Open().Read().State);
            }

            Assert.False(File.Exists(this.SavePath + ".bad"));
            Assert.Equal(SaveFileState.Read, this.Open().Read().State);
        }

        [Fact]
        public void AFileThatCantBeWrittenLeavesTheOldOne()
        {
            this.Open().Write(With(1));

            // A folder with the temporary file's name stands in for a full disk.
            Directory.CreateDirectory(this.SavePath + ".tmp");
            Assert.ThrowsAny<Exception>(() => this.Open().Write(With(2)));
            Assert.Equal(new[] { 1 }, this.Open().Read().Value.TrackedAchievements);
        }

        [Fact]
        public void StoppedBetweenTheTwoFilesItReadsTheNewOne()
        {
            this.Open().Write(With(1));
            File.Move(this.SavePath, this.SavePath + ".bak");
            File.WriteAllText(this.SavePath + ".tmp", "{\"TrackedAchievements\":[1,2]}");
            var (state, value) = this.Open().Read();
            Assert.Equal(SaveFileState.Read, state);
            Assert.Equal(new[] { 1, 2 }, value.TrackedAchievements);
            Assert.True(File.Exists(this.SavePath));
        }

        // Killed while writing, and then the player deletes the file to start over, before or after the next start.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HalfAFileDoesntBringADeletedOneBack(bool startedInBetween)
        {
            this.Open().Write(With(1));
            this.Open().Write(With(2));
            File.WriteAllText(this.SavePath + ".tmp", startedInBetween ? "{}" : "{\"Tracked");

            if (startedInBetween)
            {
                Assert.Equal(new[] { 2 }, this.Open().Read().Value.TrackedAchievements);
            }

            File.Delete(this.SavePath);
            Assert.Equal(SaveFileState.New, this.Open().Read().State);
        }

        // A player who deletes the file to start over does start over.
        [Fact]
        public void ADeletedFileDoesntComeBackFromTheBackup()
        {
            this.Open().Write(With(1));
            this.Open().Write(With(2));
            File.Delete(this.SavePath);
            Assert.Equal(SaveFileState.New, this.Open().Read().State);
        }
    }
}
