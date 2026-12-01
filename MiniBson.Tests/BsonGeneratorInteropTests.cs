using System.Buffers;

namespace MiniBson.Tests;

/// <summary>
/// An interface that another assembly could declare: it names only BCL types, so it does not
/// depend on the copy of <see cref="BsonWriter"/> and <see cref="BsonReader"/> that the
/// source-only package compiles into each assembly.
/// </summary>
public interface IMessageSerializer
{
    IReadOnlyList<Type> SupportedTypes { get; }

    bool IsSupported(Type type);

    int GetSerializedSize(object input);

    void Serialize(object input, IBufferWriter<byte> output);

    object? Deserialize(ReadOnlySpan<byte> document, Type type);
}

/// <summary>
/// The generated members implement the interface. This partial declaration has no body.
/// </summary>
[BsonSerializable(typeof(SimpleType))]
[BsonSerializable(typeof(NestedType))]
public partial class InteropBsonContext : IMessageSerializer;

/// <summary>
/// A static member of the user's declaration reads <see cref="SupportedTypes"/> while the context's
/// static fields initialize, in whatever order the compiler puts the partial declarations.
/// </summary>
[BsonSerializable(typeof(SimpleType))]
public partial class StaticRegistryBsonContext : IMessageSerializer
{
    public static readonly StaticRegistryBsonContext Instance = new();

    public static readonly int RegisteredCount = Instance.SupportedTypes.Count;
}

/// <summary>
/// The members that let code outside the context's assembly use it through an interface of its own.
/// </summary>
[TestClass]
public sealed class BsonGeneratorInteropTests
{
    private readonly IMessageSerializer _serializer = new InteropBsonContext();

    [TestMethod]
    public void SupportedTypesListsRegisteredTypesInOrder()
    {
        CollectionAssert.AreEqual(
            new[] { typeof(SimpleType), typeof(NestedType) },
            _serializer.SupportedTypes.ToArray());
    }

    [TestMethod]
    public void SupportedTypesIsReadyForStaticInitializersOfTheContext()
    {
        Assert.AreEqual(1, StaticRegistryBsonContext.RegisteredCount);
    }

    [TestMethod]
    public void IsSupportedOnlyForRegisteredTypes()
    {
        Assert.IsTrue(_serializer.IsSupported(typeof(SimpleType)));
        Assert.IsFalse(_serializer.IsSupported(typeof(TypeWithArrays)), "Registered in another context only.");
        Assert.IsFalse(_serializer.IsSupported(typeof(string)));
    }

    [TestMethod]
    public void BufferWriterOverloadWritesTheSameBytesAsBsonWriter()
    {
        var value = new SimpleType { Name = "Ada", Age = 37, IsActive = true };

        var viaInterface = new ArrayBufferWriter<byte>();
        _serializer.Serialize(value, viaInterface);

        var viaWriter = BsonTestWriter.Raw(writer => new InteropBsonContext().Serialize(value, writer));

        CollectionAssert.AreEqual(viaWriter, viaInterface.WrittenSpan.ToArray());
        Assert.AreEqual(_serializer.GetSerializedSize(value), viaInterface.WrittenCount);
    }

    [TestMethod]
    public void SpanOverloadReadsWhatTheBufferWriterOverloadWrote()
    {
        var value = new SimpleType { Name = "Ada", Age = 37, IsActive = true };
        var output = new ArrayBufferWriter<byte>();
        _serializer.Serialize(value, output);

        var copy = (SimpleType?)_serializer.Deserialize(output.WrittenSpan, typeof(SimpleType));

        Assert.IsNotNull(copy);
        Assert.AreEqual("Ada", copy.Name);
        Assert.AreEqual(37, copy.Age);
        Assert.IsTrue(copy.IsActive);
    }

    [TestMethod]
    public void UnregisteredTypeThrowsThroughTheInterface()
    {
        Assert.Throws<NotSupportedException>(() => _serializer.Serialize("not a model", new ArrayBufferWriter<byte>()));
        Assert.Throws<NotSupportedException>(() => _serializer.Deserialize(ReadOnlySpan<byte>.Empty, typeof(string)));
    }
}
