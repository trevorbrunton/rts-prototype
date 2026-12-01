using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// Engine-code stripping on iOS drops component classes that no script names. CreatePrimitive adds a collider
    /// natively, so the collider types it adds have to be kept by Assets/link.xml, or the player logs
    /// "Can't add component because class ... doesn't exist" for every primitive.
    /// </summary>
    public class StrippingTests
    {
        static readonly Dictionary<string, string> ColliderFor = new Dictionary<string, string>
        {
            { "Cube", "BoxCollider" }, { "Sphere", "SphereCollider" }, { "Capsule", "CapsuleCollider" },
            { "Cylinder", "CapsuleCollider" }, { "Plane", "MeshCollider" }, { "Quad", "MeshCollider" },
        };

        static HashSet<string> PreservedTypes()
        {
            Assert.IsTrue(File.Exists("Assets/link.xml"), "Assets/link.xml is missing");
            var doc = XDocument.Load("Assets/link.xml");
            return new HashSet<string>(doc.Descendants("type").Select(t => (string)t.Attribute("fullname")));
        }

        static IEnumerable<string> ScriptSources() =>
            Directory.GetFiles("Assets/Game/Scripts", "*.cs", SearchOption.AllDirectories)
                .Where(p => !p.Replace('\\', '/').Contains("/Editor/")).Select(File.ReadAllText);

        [Test]
        public void EveryColliderAPrimitiveAddsSurvivesStripping()
        {
            var preserved = PreservedTypes();
            var src = string.Join("\n", ScriptSources());
            var used = Regex.Matches(src, @"PrimitiveType\.(\w+)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            Assert.IsNotEmpty(used, "no primitives found; the scan is broken");
            foreach (var prim in used)
            {
                var collider = ColliderFor[prim];
                // a type the scripts name directly is kept anyway (AddComponent<BoxCollider>, for example)
                if (Regex.IsMatch(src, @"\b" + collider + @"\b")) continue;
                CollectionAssert.Contains(preserved, "UnityEngine." + collider, $"PrimitiveType.{prim} adds a {collider} that stripping removes");
            }
        }

        [Test]
        public void LinkXmlPreservesTypesNotWholeAssemblies()
        {
            var doc = XDocument.Load("Assets/link.xml");
            foreach (var a in doc.Descendants("assembly"))
                Assert.IsNull(a.Attribute("preserve"), $"{a.Attribute("fullname")} keeps a whole assembly; list the types instead");
        }
    }
}
