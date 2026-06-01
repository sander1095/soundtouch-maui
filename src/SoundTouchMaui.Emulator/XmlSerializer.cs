using System.Xml;
using System.Xml.Serialization;

namespace SoundTouchMaui.Emulator;

/// <summary>
/// Serializes model objects to XML strings without the XML declaration or namespace attributes.
/// </summary>
public static class XmlHelper
{
    private static readonly XmlSerializerNamespaces EmptyNamespaces = new([XmlQualifiedName.Empty]);
    private static readonly XmlWriterSettings WriterSettings = new()
    {
        OmitXmlDeclaration = true,
        Indent = false,
    };

    public static string Serialize<T>(T value)
        where T : class
    {
        var serializer = XmlSerializerCache<T>.Instance;
        using var stringWriter = new StringWriter();
        using var xmlWriter = XmlWriter.Create(stringWriter, WriterSettings);
        serializer.Serialize(xmlWriter, value, EmptyNamespaces);
        return stringWriter.ToString();
    }

    private static class XmlSerializerCache<T>
    {
        public static readonly System.Xml.Serialization.XmlSerializer Instance = new(typeof(T));
    }
}
