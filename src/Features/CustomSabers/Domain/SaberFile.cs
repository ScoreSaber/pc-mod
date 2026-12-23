namespace ScoreSaber.Features.CustomSabers.Domain {
    internal class SaberFile {
        internal SaberFile(string path, string name, string sha256, long sizeBytes) {
            Path = path;
            Name = name;
            Sha256 = sha256;
            SizeBytes = sizeBytes;
        }

        internal string Path { get; }
        internal string Name { get; }
        internal string Sha256 { get; }
        internal long SizeBytes { get; }
    }
}
