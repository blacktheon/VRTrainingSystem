using System.Text;
using System.Text.Json;

namespace VRNet.Backend;

public sealed class ArchiveException(int code,string message) : Exception(message)
{ public int Code {get;}=code; }

internal static class ArchiveJson
{
    internal static readonly JsonSerializerOptions Options = new() { IncludeFields=true,MaxDepth=64 };
    internal static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path),Options) ?? throw new InvalidDataException("Missing stored metadata.");
    internal static void Save<T>(string path,T data)
    {
        string temporary=path+".tmp";
        using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None))
        { JsonSerializer.Serialize(stream,data,Options); stream.Flush(true); }
        File.Move(temporary,path,true);
    }
    internal static byte[] Bytes<T>(T data)=>JsonSerializer.SerializeToUtf8Bytes(data,Options);
    internal static JsonDocument Parse(string value)=>JsonDocument.Parse(value,new JsonDocumentOptions{MaxDepth=64});
}
