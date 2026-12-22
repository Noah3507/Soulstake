using System;
using System.Collections.Generic;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    public enum VnResourceKind { Background, Character, Cg, Bgm, Sfx }

    [Serializable]
    public sealed class VnResourceEntry
    {
        public VnResourceKind Kind;
        public string Id;
        [Tooltip("Expression, characters only.")]
        public string Variant;
        public Sprite Sprite;
        public AudioClip Clip;
        [Tooltip("Comes from a TODO_ file.")]
        public bool IsTemporary;
    }

    /// <summary>Per-character placement, kept when the catalog is rebuilt.</summary>
    [Serializable]
    public sealed class VnCharacterPlacement
    {
        public string Id;
        [Min(0.01f)] public float Scale = 1;
        [Tooltip("Pixels at 1920x1080.")]
        public Vector2 Offset;
        [Tooltip("The source art faces left.")]
        public bool MirrorSource;
    }

    /// <summary>Maps the IDs written in the tables to Unity assets. Entries are generated from file names.</summary>
    [CreateAssetMenu(menuName = "Soulstake/Visual Novel/Resource Catalog")]
    public sealed class VnResourceCatalog : ScriptableObject
    {
        public List<VnResourceEntry> Entries = new List<VnResourceEntry>();
        public List<VnCharacterPlacement> Placements = new List<VnCharacterPlacement>();

        /// <summary>Null when missing or ambiguous; an ambiguous ID never picks one of its files silently.</summary>
        public VnResourceEntry Find(VnResourceKind kind, string id, string variant = "")
        {
            VnResourceEntry found = null;
            foreach (var e in Entries)
            {
                if (e.Kind != kind || e.Id != id || (e.Variant ?? "") != (variant ?? "")) continue;
                if (found != null) return null;
                found = e;
            }
            return found;
        }

        public VnCharacterPlacement FindPlacement(string id) => Placements.Find(p => p.Id == id);

        public List<string> FindAmbiguous()
        {
            var seen = new HashSet<string>();
            var ambiguous = new List<string>();
            foreach (var e in Entries)
            {
                var key = Describe(e.Kind, e.Id, e.Variant);
                if (!seen.Add(key) && !ambiguous.Contains(key)) ambiguous.Add(key);
            }
            return ambiguous;
        }

        public static string Describe(VnResourceKind kind, string id, string variant) =>
            string.IsNullOrEmpty(variant) ? $"{kind}/{id}" : $"{kind}/{id}/{variant}";

        /// <summary>Reports every resource a scenario can request that has no final asset.</summary>
        public static void Check(VnScenario scenario, VnResourceCatalog catalog, VnReport report)
        {
            const string file = "Catalog";
            if (catalog != null)
                foreach (var key in catalog.FindAmbiguous())
                    report.Add(VnSeverity.Warning, "resource.ambiguous", file, 0, "같은 ID에 파일이 여러 개라 임시 표시로 대체합니다.", id: key);

            var seen = new HashSet<string>();
            void Need(VnGroup g, VnCommand c, VnResourceKind kind, string id, string variant = "")
            {
                var key = Describe(kind, id, variant);
                if (!seen.Add(key)) return;
                var entry = catalog != null ? catalog.Find(kind, id, variant) : null;
                if (entry == null)
                    report.Add(VnSeverity.Warning, "resource.missing", c.File, c.Row, "리소스가 없어 TODO_ 임시 표시를 사용합니다.", g.Scene.Id, g.Step.ToString(), key);
                else if (entry.IsTemporary)
                    report.Add(VnSeverity.Info, "resource.temporary", c.File, c.Row, "TODO_ 임시 파일을 사용합니다.", g.Scene.Id, g.Step.ToString(), key);
            }

            foreach (var group in scenario.AllGroups)
            {
                foreach (var c in group.Commands)
                {
                    switch (c.Type)
                    {
                        case VnCmd.Show:
                        case VnCmd.Expr: Need(group, c, VnResourceKind.Character, c.Target, c.Expression); break;
                        case VnCmd.Bg: Need(group, c, VnResourceKind.Background, c.Target); break;
                        case VnCmd.Cg: Need(group, c, VnResourceKind.Cg, c.Target); break;
                        case VnCmd.Bgm: if (c.Target != "stop") Need(group, c, VnResourceKind.Bgm, c.Target); break;
                        case VnCmd.Sfx: Need(group, c, VnResourceKind.Sfx, c.Target); break;
                    }
                }
            }
        }
    }
}
