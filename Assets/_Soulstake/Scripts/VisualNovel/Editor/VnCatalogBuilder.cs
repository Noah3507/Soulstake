using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Soulstake.VisualNovel.Editor
{
    /// <summary>
    /// Fills a catalog from the files next to it: Background/id.png, Cg/id.png, Bgm/id.wav, Sfx/id.wav and
    /// Character/id/expression.png. A TODO_ prefix marks a temporary file that a final one replaces.
    /// </summary>
    public static class VnCatalogBuilder
    {
        private const string TemporaryPrefix = "TODO_";

        [MenuItem("Soulstake/Visual Novel/Rebuild Resource Catalogs")]
        public static void RebuildAll()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(VnResourceCatalog)))
                foreach (var note in Rebuild(AssetDatabase.LoadAssetAtPath<VnResourceCatalog>(AssetDatabase.GUIDToAssetPath(guid))))
                    Debug.LogWarning(note);
        }

        /// <summary>Returns notes about ambiguous or superseded files. Saves only when something changed.</summary>
        public static List<string> Rebuild(VnResourceCatalog catalog)
        {
            var notes = new List<string>();
            var root = Path.GetDirectoryName(AssetDatabase.GetAssetPath(catalog)).Replace('\\', '/');
            var found = new List<VnResourceEntry>();
            foreach (VnResourceKind kind in Enum.GetValues(typeof(VnResourceKind)))
            {
                var folder = $"{root}/{kind}";
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                var audio = kind == VnResourceKind.Bgm || kind == VnResourceKind.Sfx;
                foreach (var path in AssetDatabase.FindAssets(audio ? "t:AudioClip" : "t:Texture2D", new[] { folder })
                             .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(p => p, StringComparer.Ordinal))
                {
                    var entry = CreateEntry(kind, folder, path, notes);
                    if (entry != null) found.Add(entry);
                }
            }

            var entries = new List<VnResourceEntry>();
            foreach (var group in found.GroupBy(e => VnResourceCatalog.Describe(e.Kind, e.Id, e.Variant)))
            {
                var final = group.Where(e => !e.IsTemporary).ToList();
                if (final.Count > 0 && final.Count < group.Count()) notes.Add($"{group.Key}: 정식 파일이 있어 TODO_ 파일을 쓰지 않습니다.");
                var used = final.Count > 0 ? final : group.ToList();
                if (used.Count > 1) notes.Add($"{group.Key}: 같은 ID의 파일이 {used.Count}개입니다. 하나만 남겨 주세요.");
                entries.AddRange(used);
            }

            if (!Same(catalog.Entries, entries))
            {
                catalog.Entries = entries;
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssetIfDirty(catalog);
            }
            return notes;
        }

        private static VnResourceEntry CreateEntry(VnResourceKind kind, string folder, string path, List<string> notes)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var temporary = name.StartsWith(TemporaryPrefix, StringComparison.Ordinal);
            if (temporary) name = name.Substring(TemporaryPrefix.Length);
            var entry = new VnResourceEntry { Kind = kind, Id = name, Variant = "", IsTemporary = temporary };

            if (kind == VnResourceKind.Character)
            {
                var parts = path.Substring(folder.Length + 1).Split('/');
                if (parts.Length != 2)
                {
                    notes.Add($"{path}: 인물 그림은 Character/인물ID/표정 형식의 경로에 두어야 합니다.");
                    return null;
                }
                entry.Id = parts[0];
                entry.Variant = name;
            }

            if (kind == VnResourceKind.Bgm || kind == VnResourceKind.Sfx)
            {
                entry.Clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                return entry;
            }

            if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            entry.Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            return entry;
        }

        private static bool Same(List<VnResourceEntry> a, List<VnResourceEntry> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
                if (a[i].Kind != b[i].Kind || a[i].Id != b[i].Id || (a[i].Variant ?? "") != b[i].Variant ||
                    a[i].Sprite != b[i].Sprite || a[i].Clip != b[i].Clip || a[i].IsTemporary != b[i].IsTemporary) return false;
            return true;
        }
    }
}
