using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence.Files
{
    /// <summary>Stores one profile collection with two copies of the latest committed document.</summary>
    public sealed class RecoverableFileSaveDocumentStorage : ISaveDocumentStorage, IDisposable
    {
        private const int Format = 1;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly object gate = new object();
        private readonly string directory;
        private readonly string collection;
        private readonly string commitPath;
        private readonly FileStream lease;
        private bool disposed;
        private bool blocked;
        internal Action<string> CommitCheckpoint { get; set; }

        private RecoverableFileSaveDocumentStorage(string profileDirectory, string collection, bool create)
        {
            if (string.IsNullOrWhiteSpace(profileDirectory)) throw new ArgumentException("Supply a profile directory.", nameof(profileDirectory));
            if (string.IsNullOrWhiteSpace(collection)) throw new ArgumentException("Supply a collection.", nameof(collection));
            directory = Path.GetFullPath(profileDirectory);
            this.collection = collection;
            commitPath = Path.Combine(directory, "profile.commit");
            if (create) Directory.CreateDirectory(directory);
            else if (!Directory.Exists(directory)) throw new SaveRecoveryRequiredException("The profile directory is missing.");
            var lockPath = Path.Combine(directory, "profile.lock");
            lease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                if (create)
                {
                    foreach (var path in Directory.EnumerateFileSystemEntries(directory))
                        if (path != lockPath) throw new IOException("The profile directory contains existing data.");
                    Publish(null, null, CancellationToken.None);
                }
                else
                {
                    var current = ReadCommit();
                    ReadVerified(current);
                    ReclaimAbandonedWrites(current);
                }
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        public static RecoverableFileSaveDocumentStorage Create(string profileDirectory, string collection) =>
            new RecoverableFileSaveDocumentStorage(profileDirectory, collection, true);

        public static RecoverableFileSaveDocumentStorage Open(string profileDirectory, string collection) =>
            new RecoverableFileSaveDocumentStorage(profileDirectory, collection, false);

        public Task<string> ReadAsync(string collection, CancellationToken cancellationToken) =>
            Run(collection, cancellationToken, () =>
            {
                var bytes = ReadVerified(ReadCommit());
                return bytes == null ? null : Utf8.GetString(bytes);
            });

        public Task WriteAsync(string collection, string document, CancellationToken cancellationToken)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            return WriteCore(collection, Utf8.GetBytes(document), cancellationToken);
        }

        public Task DeleteAsync(string collection, CancellationToken cancellationToken) =>
            WriteCore(collection, null, cancellationToken);

        private Task WriteCore(string collection, byte[] bytes, CancellationToken token) =>
            Run(collection, token, () =>
            {
                var previous = ReadCommit();
                ReadVerified(previous);
                Publish(previous, bytes, token);
                return true;
            });

        private Task<T> Run<T>(string requestedCollection, CancellationToken token, Func<T> operation) =>
            Task.Run(() =>
            {
                lock (gate)
                {
                    if (disposed) throw new ObjectDisposedException(nameof(RecoverableFileSaveDocumentStorage));
                    if (requestedCollection != collection) throw new ArgumentException("The collection does not match this profile.");
                    if (blocked) throw new SaveRecoveryRequiredException("Reopen the profile to verify its committed state.");
                    token.ThrowIfCancellationRequested();
                    try { return operation(); }
                    catch (SaveRecoveryRequiredException) { blocked = true; throw; }
                    catch (UnauthorizedAccessException) { blocked = true; throw; }
                    catch (DecoderFallbackException error)
                    {
                        blocked = true;
                        throw new SaveRecoveryRequiredException("The committed document is not valid UTF-8.", error);
                    }
                }
            }, token);

        private void Publish(Commit previous, byte[] bytes, CancellationToken token)
        {
            if (previous != null) File.Delete(Intent(previous.Id));
            var next = new Commit
            {
                Generation = checked((previous?.Generation ?? 0) + 1),
                Id = Guid.NewGuid(),
                Length = bytes?.LongLength ?? -1,
                Digest = Hash(bytes ?? Array.Empty<byte>())
            };
            var stage = PendingCommit(next.Id);
            bool publishing = false;
            try
            {
                Flush(Intent(next.Id), Array.Empty<byte>());
                if (bytes != null)
                {
                    CommitCheckpoint?.Invoke("before-first-copy");
                    Flush(Replica(next, 0), bytes);
                    CommitCheckpoint?.Invoke("between-copies");
                    Flush(Replica(next, 1), bytes);
                }
                Flush(stage, EncodeCommit(next));
                CommitCheckpoint?.Invoke("before-publication");
                token.ThrowIfCancellationRequested();
                publishing = true;
                if (previous == null) File.Move(stage, commitPath);
                else File.Replace(stage, commitPath, null);
                CommitCheckpoint?.Invoke("after-publication");
            }
            catch (Exception error) when (publishing)
            {
                blocked = true;
                throw new SaveRecoveryRequiredException("Commit outcome must be verified by reopening the profile.", error);
            }
            finally
            {
                if (!publishing)
                {
                    TryDelete(stage);
                    TryDelete(Replica(next, 0));
                    TryDelete(Replica(next, 1));
                    TryDelete(Intent(next.Id));
                }
            }

            if (previous != null && previous.Length >= 0)
                for (int copy = 0; copy < 2; copy++) ReclaimVerified(previous, copy);
            TryDelete(Intent(next.Id));
        }

        private byte[] ReadVerified(Commit commit)
        {
            if (commit.Length == -1) return null;
            Exception failure = null;
            for (int copy = 0; copy < 2; copy++)
            {
                try
                {
                    var bytes = ReadReplica(commit, copy);
                    if (bytes != null) return bytes;
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    failure = error;
                }
            }
            throw new SaveRecoveryRequiredException("Neither replica matches the latest profile commit.", failure);
        }

        private byte[] ReadReplica(Commit commit, int copy)
        {
            try
            {
                var path = Replica(commit, copy);
                using var stream = File.OpenRead(path);
                if (stream.Length != commit.Length || stream.Length > int.MaxValue) return null;
                using var reader = new BinaryReader(stream);
                var bytes = reader.ReadBytes((int)commit.Length);
                return bytes.LongLength == commit.Length && Equal(Hash(bytes), commit.Digest) ? bytes : null;
            }
            catch (FileNotFoundException) { return null; }
        }

        private Commit ReadCommit()
        {
            try
            {
                var raw = File.ReadAllBytes(commitPath);
                if (raw.Length < 32) throw new InvalidDataException("Incomplete commit record.");
                var body = new byte[raw.Length - 32];
                var digest = new byte[32];
                Buffer.BlockCopy(raw, 0, body, 0, body.Length);
                Buffer.BlockCopy(raw, body.Length, digest, 0, digest.Length);
                if (!Equal(Hash(body), digest)) throw new InvalidDataException("Commit record checksum mismatch.");
                using var stream = new MemoryStream(body);
                using var reader = new BinaryReader(stream, Utf8);
                if (reader.ReadInt32() != Format || reader.ReadString() != collection)
                    throw new InvalidDataException("Unknown commit format or collection.");
                var commit = new Commit
                {
                    Generation = reader.ReadInt64(),
                    Id = new Guid(reader.ReadBytes(16)),
                    Length = reader.ReadInt64(),
                    Digest = reader.ReadBytes(32)
                };
                if (commit.Generation < 1 || commit.Id == Guid.Empty || commit.Length < -1 ||
                    commit.Length > int.MaxValue || commit.Digest.Length != 32 || stream.Position != stream.Length ||
                    (commit.Length == -1 && !Equal(commit.Digest, Hash(Array.Empty<byte>()))))
                    throw new InvalidDataException("Invalid commit metadata.");
                return commit;
            }
            catch (Exception error) when (error is FileNotFoundException || error is EndOfStreamException ||
                error is InvalidDataException || error is ArgumentException || error is FormatException)
            {
                throw new SaveRecoveryRequiredException("The latest profile commit cannot be verified.", error);
            }
        }

        private byte[] EncodeCommit(Commit commit)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
            writer.Write(Format);
            writer.Write(collection);
            writer.Write(commit.Generation);
            writer.Write(commit.Id.ToByteArray());
            writer.Write(commit.Length);
            writer.Write(commit.Digest);
            writer.Flush();
            writer.Write(Hash(stream.ToArray()));
            writer.Flush();
            return stream.ToArray();
        }

        private static void Flush(string path, byte[] bytes)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }

        private string Replica(Commit commit, int copy) =>
            Path.Combine(directory, commit.Id.ToString("N") + "." + copy + ".profile");

        private string Intent(Guid id) => Path.Combine(directory, id.ToString("N") + ".intent");

        private string PendingCommit(Guid id) => Path.Combine(directory, id.ToString("N") + ".stage");

        private void ReclaimAbandonedWrites(Commit current)
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.intent"))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) ||
                    !string.Equals(path, Intent(id), StringComparison.Ordinal)) continue;
                if (id != current.Id)
                {
                    var abandoned = new Commit { Id = id };
                    TryDelete(PendingCommit(id));
                    TryDelete(Replica(abandoned, 0));
                    TryDelete(Replica(abandoned, 1));
                }
                TryDelete(path);
            }
        }

        private void ReclaimVerified(Commit commit, int copy)
        {
            try
            {
                if (ReadReplica(commit, copy) != null) File.Delete(Replica(commit, copy));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static byte[] Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(bytes);
        }

        private static bool Equal(byte[] left, byte[] right) =>
            System.Linq.Enumerable.SequenceEqual(left, right);

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                lease.Dispose();
            }
        }

        private sealed class Commit
        {
            public long Generation;
            public Guid Id;
            public long Length;
            public byte[] Digest;
        }
    }
}
