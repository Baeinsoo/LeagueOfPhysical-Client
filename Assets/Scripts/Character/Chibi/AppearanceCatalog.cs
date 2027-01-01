using System.Collections.Generic;
using LOP.MasterData;
using UnityEngine;

namespace LOP
{
    public readonly struct AppearanceColorOption
    {
        public readonly int Id;
        public readonly string Name;
        public readonly Color Color;

        public AppearanceColorOption(int id, string name, Color color)
        {
            Id = id; Name = name; Color = color;
        }
    }

    /// <summary>고를 수 있는 얼굴형·눈코입·머리 모양 하나.</summary>
    public readonly struct AppearancePartOption
    {
        public readonly int Id;
        public readonly string Name;
        /// <summary>메시 이름의 뒷부분 — "Boy"면 머리 모양은 Hair_Boy, 눈코입은 Head_Boy다. 얼굴형이면 <see cref="HeadShapes"/>의 이름.</summary>
        public readonly string AssetName;

        public AppearancePartOption(int id, string name, string assetName)
        {
            Id = id; Name = name; AssetName = assetName;
        }
    }

    /// <summary>
    /// 캐릭터 외형표 — 색 번호(마스터데이터 TbAppearanceColor)를 색으로, 부위 번호(TbAppearancePart)를 메시 이름으로 바꾼다.
    /// 0(모름)·없는 번호·다른 부위의 번호는 그 부위 기본색으로 그린다 — 옛 서버나 지워진 색이 화면을 깨뜨리지 않게.
    /// </summary>
    public sealed class AppearanceCatalog
    {
        public const string SkinPart = "skin";
        public const string HairPart = "hair";

        public const string HeadShapePart = "head_shape";
        public const string FacePart = "face";
        public const string HairStylePart = "hair_style";

        private readonly Dictionary<int, AppearanceColor> _byId = new();
        private readonly Dictionary<string, List<AppearanceColorOption>> _optionsByPart = new();
        private readonly Dictionary<string, int> _defaultByPart = new();
        private readonly Dictionary<string, List<AppearancePartOption>> _partsByKind = new();

        [VContainer.Inject]
        public AppearanceCatalog(LOPMasterData masterData) : this(masterData.Tables.TbAppearanceColor, masterData.Tables.TbAppearancePart)
        {
        }

        public AppearanceCatalog(TbAppearanceColor table, TbAppearancePart parts)
        {
            var partRows = new List<AppearancePart>(parts.DataList);
            partRows.Sort((a, b) => a.DisplayOrder != b.DisplayOrder ? a.DisplayOrder.CompareTo(b.DisplayOrder) : a.Id.CompareTo(b.Id));
            foreach (var row in partRows)
            {
                if (!_partsByKind.TryGetValue(row.Part, out var options)) _partsByKind[row.Part] = options = new List<AppearancePartOption>();
                options.Add(new AppearancePartOption(row.Id, row.Name, row.AssetName));
            }

            var rows = new List<AppearanceColor>(table.DataList);
            rows.Sort((a, b) => a.DisplayOrder != b.DisplayOrder ? a.DisplayOrder.CompareTo(b.DisplayOrder) : a.Id.CompareTo(b.Id));
            foreach (var row in rows)
            {
                _byId[row.Id] = row;
                if (!_optionsByPart.TryGetValue(row.Part, out var options))
                {
                    _optionsByPart[row.Part] = options = new List<AppearanceColorOption>();
                }
                options.Add(new AppearanceColorOption(row.Id, row.Name, ParseHex(row.Hex)));
                if (row.IsDefault)
                {
                    _defaultByPart[row.Part] = row.Id;
                }
            }
        }

        /// <summary>그 부위에서 고를 수 있는 모양 전부, 보이는 순서대로.</summary>
        public IReadOnlyList<AppearancePartOption> Parts(string kind) =>
            _partsByKind.TryGetValue(kind, out var options) ? options : (IReadOnlyList<AppearancePartOption>)System.Array.Empty<AppearancePartOption>();

        /// <summary>그 번호의 메시 이름. 0(몸의 원래 것)·없는 번호·다른 부위의 번호면 null.</summary>
        public string AssetOf(string kind, int id)
        {
            foreach (var option in Parts(kind)) if (option.Id == id) return option.AssetName;
            return null;
        }

        /// <summary>그 메시를 쓰는 번호. 표에 없으면 0.</summary>
        public int IdOfAsset(string kind, string assetName)
        {
            foreach (var option in Parts(kind)) if (option.AssetName == assetName) return option.Id;
            return 0;
        }

        /// <summary>그 부위에서 기본이 아닌 색을 골랐으면 그 색, 아니면(모름·기본·지워진 번호) null — 캐릭터가 처음부터 가진 색으로 그린다.</summary>
        public Color? Chosen(string part, int id)
        {
            int resolved = Resolve(part, id);
            return resolved == DefaultId(part) ? (Color?)null : ColorOf(part, resolved);
        }

        public Color Skin(int id) => ColorOf(SkinPart, id);
        public Color Hair(int id) => ColorOf(HairPart, id);

        public IReadOnlyList<AppearanceColorOption> Options(string part) =>
            _optionsByPart.TryGetValue(part, out var options) ? options : (IReadOnlyList<AppearanceColorOption>)System.Array.Empty<AppearanceColorOption>();

        public int DefaultId(string part) => _defaultByPart.TryGetValue(part, out var id) ? id : 0;

        public string NameOf(int id) => _byId.TryGetValue(id, out var row) ? row.Name : "";

        /// <summary>그 부위의 번호가 맞으면 그 번호, 아니면 기본 번호.</summary>
        public int Resolve(string part, int id) => _byId.TryGetValue(id, out var row) && row.Part == part ? id : DefaultId(part);

        private Color ColorOf(string part, int id)
        {
            int resolved = Resolve(part, id);
            return _byId.TryGetValue(resolved, out var row) ? ParseHex(row.Hex) : Color.magenta;
        }

        private static Color ParseHex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
