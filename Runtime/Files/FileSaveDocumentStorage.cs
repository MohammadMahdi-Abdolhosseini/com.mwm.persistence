using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence.Files
{
    /// <summary>Stores each collection as a .save file in one directory.</summary>
    public sealed class FileSaveDocumentStorage : ISaveDocumentStorage
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string rootDirectory;

        public FileSaveDocumentStorage(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
                throw new ArgumentException("A save directory is required.", nameof(rootDirectory));

            this.rootDirectory = Path.GetFullPath(rootDirectory);
        }

        public async Task<string> ReadAsync(string collection, CancellationToken cancellationToken)
        {
            string path = GetPath(collection);
            try
            {
                return await File.ReadAllTextAsync(path, Utf8, cancellationToken).ConfigureAwait(false);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        public Task WriteAsync(string collection, string document, CancellationToken cancellationToken)
        {
            string path = GetPath(collection);
            if (document == null)
                throw new ArgumentNullException(nameof(document));

            return Task.Run(() => WriteDocument(path, document, cancellationToken), cancellationToken);
        }

        public Task DeleteAsync(string collection, CancellationToken cancellationToken)
        {
            string path = GetPath(collection);
            return Task.Run(() =>
            {
                try
                {
                    File.Delete(path);
                }
                catch (DirectoryNotFoundException)
                {
                    // A missing save directory already has the requested state.
                }
            }, cancellationToken);
        }

        private string GetPath(string collection)
        {
            if (string.IsNullOrWhiteSpace(collection) ||
                collection.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                collection.Contains("/") || collection.Contains("\\") || collection.Contains(":") ||
                collection.EndsWith(".", StringComparison.Ordinal) ||
                collection.EndsWith(" ", StringComparison.Ordinal))
            {
                throw new ArgumentException("Use a plain collection name for file storage.", nameof(collection));
            }

            return Path.Combine(rootDirectory, collection + ".save");
        }

        private void WriteDocument(string path, string document, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(rootDirectory);
            string temporaryPath = Path.Combine(rootDirectory, ".mwm-" + Guid.NewGuid().ToString("N") + ".tmp");
            var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream)
                {
                    using (var writer = new StreamWriter(stream, Utf8, 1024, leaveOpen: true))
                        writer.Write(document);

                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(path))
                    File.Replace(temporaryPath, path, destinationBackupFileName: null);
                else
                    File.Move(temporaryPath, path);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
