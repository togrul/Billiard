#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace Kiy.EditorTools
{
    /// <summary>
    /// Android: the launcher activity answers kiy:// links (a shared stroke, kiy://watch/&lt;id&gt;), so a link sent in a
    /// chat opens the game. iOS gets the same scheme from PlayerSettings.iOS.iOSUrlSchemes (ProjectSetup).
    /// </summary>
    public sealed class DeepLinkManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder { get { return 10; } }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest)) return;
            var doc = new XmlDocument();
            doc.Load(manifest);
            const string android = "http://schemas.android.com/apk/res/android";
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("android", android);
            foreach (XmlElement activity in doc.SelectNodes("/manifest/application/activity", ns))
            {
                if (activity.SelectSingleNode("intent-filter/category[@android:name='android.intent.category.LAUNCHER']", ns) == null) continue;
                if (activity.SelectSingleNode("intent-filter/data[@android:scheme='kiy']", ns) != null) return;
                XmlElement filter = doc.CreateElement("intent-filter");
                foreach (var (tag, name) in new[] { ("action", "android.intent.action.VIEW"), ("category", "android.intent.category.DEFAULT"), ("category", "android.intent.category.BROWSABLE") })
                {
                    XmlElement e = doc.CreateElement(tag);
                    e.SetAttribute("name", android, name);
                    filter.AppendChild(e);
                }
                XmlElement data = doc.CreateElement("data");
                data.SetAttribute("scheme", android, "kiy");
                filter.AppendChild(data);
                activity.AppendChild(filter);
                doc.Save(manifest);
                return;
            }
        }
    }
}
#endif
