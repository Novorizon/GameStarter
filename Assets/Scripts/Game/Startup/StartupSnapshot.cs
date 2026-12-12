namespace Game
{
    /// <summary>启动画面一次刷新所需的阶段进度和下载字节数。</summary>
    public struct StartupSnapshot
    {
        public float Fraction;
        public string Message;
        public bool Downloading;
        public long CompletedBytes;
        public long TotalBytes;
    }
}
