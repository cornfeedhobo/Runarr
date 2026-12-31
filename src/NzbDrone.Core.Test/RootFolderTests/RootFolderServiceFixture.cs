using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using FluentValidation;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RootFolderTests
{
    public class RootFolderServiceFixture : CoreTest<RootFolderService>
    {
        private static string Root => Path.GetPathRoot(Path.GetTempPath());
        private static string Tv => Path.Combine(Root, "Tv");

        [TestCase(true)]
        [TestCase(false)]
        public async Task read_access_is_enough(bool empty)
        {
            var disk = Mocker.GetMock<IDiskProvider>();
            disk.Setup(d => d.FolderEmpty(Tv)).Returns(empty);
            Mocker.GetMock<IRootFolderRepository>().Setup(r => r.TryAdd(Tv, OperatingSystem.IsWindows() ? Tv.ToUpperInvariant() : Tv)).Returns(7);

            var result = await Subject.Add(Tv + new string(Path.DirectorySeparatorChar, 2));
            result.Root.Id.Should().Be(7);
            result.Root.Path.Should().Be(Tv);
            result.Accessible.Should().BeTrue();
            disk.Verify(d => d.FolderEmpty(Tv), Times.Once);
            disk.Verify(d => d.FolderWritable(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public async Task preserve_native_paths()
        {
            var paths = OperatingSystem.IsWindows() ? new[] { Root, @"\\host\share" } : new[] { "/", @"/Media\tv " };
            foreach (var path in paths)
            {
                Mocker.GetMock<IRootFolderRepository>().Setup(r => r.TryAdd(path, OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path)).Returns(1);
                (await Subject.Add(path)).Root.Path.Should().Be(path);
            }
        }

        [TestCase("")]
        [TestCase("relative")]
        [TestCase("bad\0path")]
        [TestCase(null)]
        public void invalid_input_does_not_reach_disk(string path)
        {
            Assert.ThrowsAsync<ValidationException>(() => Subject.Add(path));
            Mocker.GetMock<IDiskProvider>().VerifyNoOtherCalls();
        }

        [Test]
        public void denied_or_stalled_reads_do_not_insert()
        {
            var disk = Mocker.GetMock<IDiskProvider>();
            disk.Setup(d => d.FolderEmpty(Tv)).Throws<UnauthorizedAccessException>();
            Assert.ThrowsAsync<ValidationException>(() => Subject.Add(Tv));
            using var gate = new ManualResetEventSlim();
            disk.Setup(d => d.FolderEmpty(Tv)).Returns(() => gate.Wait(TimeSpan.FromSeconds(15)));
            try
            {
                Assert.ThrowsAsync<ValidationException>(() => Subject.Add(Tv));
                Mocker.GetMock<IRootFolderRepository>().VerifyNoOtherCalls();
            }
            finally
            {
                gate.Set();
            }
        }

        [Test]
        public async Task a_stalled_read_and_a_stalled_space_check_share_one_deadline()
        {
            var roots = Enumerable.Range(1, 4).Select(i => new RootFolder { Id = i, Path = Tv + i, PathKey = Tv + i }).ToArray();
            Mocker.GetMock<IRootFolderRepository>().Setup(r => r.All()).Returns(roots);
            var disk = Mocker.GetMock<IDiskProvider>();
            using var gate = new ManualResetEventSlim();
            disk.Setup(d => d.FolderEmpty(Tv + 1)).Returns(() => gate.Wait(TimeSpan.FromSeconds(15)));
            disk.Setup(d => d.GetAvailableSpace(Tv + 2)).Returns(() =>
            {
                gate.Wait(TimeSpan.FromSeconds(15));
                throw new IOException();
            });

            disk.Setup(d => d.GetAvailableSpace(Tv + 3)).Returns(0);
            disk.Setup(d => d.GetAvailableSpace(Tv + 4)).Returns(1L << 40);
            FolderStatus[][] replies;
            try
            {
                replies = await Task.WhenAll(Subject.All(), Subject.All()).WaitAsync(TimeSpan.FromSeconds(9));
                foreach (var reply in replies)
                {
                    reply.Select(r => r.Accessible).Should().Equal(false, true, true, true);
                    reply.Select(r => r.FreeSpace).Should().Equal(null, null, 0, 1L << 40);
                }

                disk.Verify(d => d.FolderEmpty(Tv + 1), Times.Once);
                disk.Verify(d => d.GetAvailableSpace(Tv + 2), Times.Once);
                disk.Verify(d => d.GetAvailableSpace(Tv + 1), Times.Never);
            }
            finally
            {
                gate.Set();
            }

            (await Subject.All()).Should().OnlyContain(r => r.Accessible);
            replies[0][0].Accessible.Should().BeFalse();
        }

        [Test]
        public async Task expired_queued_calls_never_reach_the_disk()
        {
            var roots = Enumerable.Range(1, 6).Select(i => new RootFolder { Id = i, Path = Tv + i, PathKey = Tv + i }).ToArray();
            Mocker.GetMock<IRootFolderRepository>().Setup(r => r.All()).Returns(roots);
            var disk = Mocker.GetMock<IDiskProvider>();
            using var gate = new ManualResetEventSlim();
            disk.Setup(d => d.FolderEmpty(It.IsAny<string>())).Returns(() => gate.Wait(TimeSpan.FromSeconds(15)));
            try
            {
                (await Subject.All()).Should().OnlyContain(r => !r.Accessible);
                disk.Verify(d => d.FolderEmpty(It.IsAny<string>()), Times.Exactly(4));
            }
            finally
            {
                gate.Set();
            }
        }

        [Test]
        public async Task deletion_does_not_wait_for_a_probe_or_restore_the_row()
        {
            var root = new RootFolder { Id = 1, Path = Tv, PathKey = Tv };
            var repo = Mocker.GetMock<IRootFolderRepository>();
            repo.SetupSequence(r => r.All()).Returns(new[] { root }).Returns(Array.Empty<RootFolder>());
            repo.SetupSequence(r => r.Remove(1)).Returns((true, true)).Returns((false, false)).Throws<IOException>();
            using var gate = new ManualResetEventSlim();
            using var started = new ManualResetEventSlim();
            var disk = Mocker.GetMock<IDiskProvider>();
            disk.Setup(d => d.FolderEmpty(Tv)).Returns(() =>
            {
                started.Set();
                return gate.Wait(TimeSpan.FromSeconds(10));
            });

            var listing = Subject.All();
            try
            {
                started.Wait(TimeSpan.FromSeconds(3)).Should().BeTrue();
                Subject.Remove(1).Should().BeTrue();
                Subject.Remove(1).Should().BeFalse();
                Assert.Throws<IOException>(() => Subject.Remove(1));
                Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<JobsUpdatedEvent>()), Times.Once);
                disk.Verify(d => d.FolderEmpty(Tv), Times.Once);
                disk.VerifyNoOtherCalls();
            }
            finally
            {
                gate.Set();
            }

            await listing;
            (await Subject.All()).Should().BeEmpty();
            repo.Verify(r => r.TryAdd(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
    }
}
