using System;

// Core's saved data only needs these markers to compile; the real ones come with the game.
namespace ProtoBuf
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)] public sealed class ProtoContractAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)] public sealed class ProtoMemberAttribute : Attribute { public int Tag; public ProtoMemberAttribute(int tag) => Tag = tag; }
}
