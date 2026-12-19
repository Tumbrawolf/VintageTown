// Empty stand-ins for libraries the game uses but this check does not need. Not part of the mod.
namespace ProtoBuf {
 using System;
 public enum ImplicitFields { None, AllPublic, AllFields }
 public enum DataFormat { Default, ZigZag, TwosComplement, FixedSize, Group }
 [AttributeUsage(AttributeTargets.All)] public class ProtoContractAttribute : Attribute { public ImplicitFields ImplicitFields; public bool SkipConstructor, UseProtoMembersOnly, AsReferenceDefault; public string Name; public int ImplicitFirstTag; public bool IgnoreListHandling; }
 [AttributeUsage(AttributeTargets.All)] public class ProtoMemberAttribute : Attribute { public ProtoMemberAttribute(int t){} public ProtoMemberAttribute(int t,string n){} public bool IsRequired, AsReference, OverwriteList, DynamicType, IsPacked; public DataFormat DataFormat; public string Name; }
 [AttributeUsage(AttributeTargets.All, AllowMultiple=true)] public class ProtoIncludeAttribute : Attribute { public ProtoIncludeAttribute(int t, Type k){} }
 [AttributeUsage(AttributeTargets.All)] public class ProtoIgnoreAttribute : Attribute { }
 [AttributeUsage(AttributeTargets.All)] public class ProtoAfterDeserializationAttribute : Attribute { }
 [AttributeUsage(AttributeTargets.All)] public class ProtoBeforeSerializationAttribute : Attribute { }
 [AttributeUsage(AttributeTargets.All)] public class ProtoEnumAttribute : Attribute { public string Name; public int Value; }
 public static class Serializer { public static void Serialize<T>(System.IO.Stream s, T t){} public static T Deserialize<T>(System.IO.Stream s)=>default; public static object Deserialize(Type t, System.IO.Stream s)=>null; }
}
namespace Cairo { public class Context:System.IDisposable{ public Context(object s=null){} public void Dispose(){} } public class Surface:System.IDisposable{public void Dispose(){}} public class ImageSurface:Surface{} public class SurfacePattern{} public class Matrix{} public class FontOptions{} public struct TextExtents{} public struct FontExtents{} public enum FontSlant{Normal,Italic,Oblique} public enum FontWeight{Normal,Bold} }
namespace SkiaSharp { public struct SKColor{} public class SKBitmap{} }
namespace OpenTK.Mathematics { public struct Vector3d{} public struct Vector2{} }
namespace OpenTK.Graphics.OpenGL { public enum PixelType{} public enum PixelInternalFormat{} public enum PixelFormat{} }
namespace OpenTK.Windowing.Desktop { public class GameWindow{} }
namespace OpenTK.Windowing.GraphicsLibraryFramework { public enum MouseButton{} }
namespace Microsoft.Data.Sqlite { public class SqliteConnection{} public class SqliteCommand{} }
namespace HarmonyLib { class X{} }
namespace Tavis { public class JsonPatch{} public class Operation{} }
namespace AnimatedGif { public class AnimatedGif{} }
namespace OpenTK.Graphics.OpenGL { public class GL{} }
namespace OpenTK.Graphics.ES11 { class X{} }
namespace System.ServiceModel.Channels { class X{} }
namespace JsonPatch.Operations.Abstractions { class X{} } namespace JsonPatch.Operations { class X{} }
