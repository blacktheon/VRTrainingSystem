namespace VRNet.Backend;

internal sealed class ArchiveFileLog(string directory):ILoggerProvider
{
    readonly object gate=new();
    public ILogger CreateLogger(string categoryName)=>new FileLogger(this,categoryName);
    public void Dispose(){ }
    void Write(string text)
    {
        lock(gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                string day=DateTime.UtcNow.ToString("yyyy-MM-dd"),file=Path.Combine(directory,day+".log");
                // Cap each day's log and retain fourteen days; recordings are never pruned here.
                if(File.Exists(file)&&new FileInfo(file).Length>10*1024*1024)File.Move(file,file+".previous",true);
                File.AppendAllText(file,text+Environment.NewLine);
                foreach(var old in Directory.EnumerateFiles(directory,"*.log*"))
                    if(File.GetLastWriteTimeUtc(old)<DateTime.UtcNow.AddDays(-14))File.Delete(old);
            }
            catch(IOException){ }
            catch(UnauthorizedAccessException){ }
        }
    }
    sealed class FileLogger(ArchiveFileLog owner,string category):ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)where TState:notnull=>null;
        public bool IsEnabled(LogLevel level)=>level>=LogLevel.Information;
        public void Log<TState>(LogLevel level,EventId id,TState state,Exception? error,Func<TState,Exception?,string> formatter)
        {if(IsEnabled(level))owner.Write($"{DateTime.UtcNow:O} {level} {category}: {formatter(state,error)} {error}");}
    }
}
