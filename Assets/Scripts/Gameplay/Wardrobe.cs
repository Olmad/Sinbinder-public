// Assets/Scripts/Gameplay/Wardrobe.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Что надето на воине — и почему именно это.
    ///
    /// Замысел записан в <c>docs/22-LOOK.md</c>: девять воинов различаются
    /// не девятью моделями, а двенадцатью предметами на общем теле.
    /// Предметы лежат в <c>Resources/Wear</c> (собирает
    /// <c>Tools/blender/wear.py</c>), а надевает их этот класс.
    ///
    /// <b>Ни одного жребия.</b> Что надето, вычисляется из того, кем воин
    /// является: ремесло, легенда, братство, опыт, имя. Тот же воин
    /// выглядит так же при каждом запуске и после каждой загрузки —
    /// иначе игрок перестаёт его узнавать, и вся затея рушится
    /// (<c>22-LOOK.md</c> §3).
    ///
    /// <b>Как предмет садится на кость.</b> Он собран в тех же
    /// координатах, что и тело, поэтому достаточно повесить его на кость
    /// с матрицей привязки этой кости (<c>bindposes</c>): она и переводит
    /// «где это лежит на теле» в «где это лежит на кости». Дальше предмет
    /// едет вместе с костью через все движения, ничего не зная о них.
    ///
    /// <b>Своя вещь оболочки.</b> Раз предмет собран в координатах тела,
    /// он садится только на то тело, по которому собран. С 27 сентября
    /// скелет стоит на своих суставах и носит череп по эталону
    /// (<c>Tools/blender/anatomy.py</c>) — наплечник, сшитый по общему телу,
    /// висел бы на нём в двух сантиметрах от плеча, обруч — вокруг пустоты.
    /// Поэтому вещь ищется сперва в <c>Wear/&lt;оболочка&gt;/</c>, и только
    /// потом в общей <c>Wear/</c>.
    /// </summary>
    public static class Wardrobe
    {
        private const string Folder = "Wear/";

        private static bool _toldAboutMissing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => _toldAboutMissing = false;

        /// <summary>Какая кость носит этот предмет.</summary>
        private static readonly Dictionary<string, string> Worn = new()
        {
            { "SaltKettle", "Head" },
            { "SaltJerkin", "Chest" },
            { "DriverCap", "Head" },
            { "DriverCape", "Chest" },
            { "OrderHelm", "Head" },
            { "OrderCross", "Chest" },
            { "TrailHat", "Head" },
            { "TrailPack", "Chest" },
            { "ForestCowl", "Chest" },
            { "RushHat", "Head" },
            { "WillowBasket", "Chest" },
            { "InnCap", "Head" },
            { "InnTowel", "Hips" },
            { "InnApron", "Chest" },
            { "Tankard", "RightHand" },
            { "ForgeBeard", "Head" },
            { "ForgeBelt", "Hips" },
            { "ForgeApron", "Chest" },
            { "ForgeHammer", "RightHand" },
            { "ChiefPelt", "Chest" },
            { "HighBanner", "Chest" },
            { "HeirHelm", "Head" },
            { "HeirPlate", "Chest" },
            { "HuntBraid", "Head" },
            { "HuntCape", "Chest" },
            { "RuneBeard", "Head" },
            { "RuneMail", "Chest" },
            { "StoneSeal", "Spine" },
            { "StoneDiadem", "Head" },
            { "SaltHelm", "Head" },
            { "SaltMantle", "Chest" },
            { "VillageKerchief", "Head" },
            { "VillageBib", "Chest" },
            { "VillageApron", "Hips" },
            { "ChapelShroud", "Chest" },
            { "ChapelRags", "Hips" },
            { "ChapelLeft", "LeftUpperLeg" },
            { "ChapelRight", "RightUpperLeg" },
            { "BanditMask", "Head" },
            { "BanditKerchief", "Head" },
            { "BanditCap", "Head" },
            { "BanditHarness", "Chest" },
            { "BanditSash", "Hips" },
            { "Hood", "Head" },
            { "WideHat", "Head" },
            { "StrawHat", "Head" },
            { "InquisitorCap", "Head" },
            { "Circlet", "Head" },
            { "Crack", "Head" },
            { "Shade", "Head" },
            { "LegendEyes", "Head" },

            { "RavenMantle", "Chest" },
            { "LegendBanner", "Chest" },
            { "RatBanner", "Chest" },        // знамя «Крыс» — не по правилам For, его носит тот, кто поднял (RatBanner)
            { "Quiver", "Chest" },
            { "Bow", "Chest" },
            { "Cloak", "Chest" },
            // Облачение Греховода (21 октября, wear.py «Греховод»).
            { "SinGarment", "Spine" },      // облачение одним куском, мягкое (08.11)
            { "SinRobe", "Spine" },
            { "SinSkirt", "Hips" },
            { "SinCloak", "Chest" },        // плащ с истрёпанным краем (26.10)
            { "SinSleeveLeft", "LeftUpperArm" },
            { "SinSleeveRight", "RightUpperArm" },
            { "SinCuffLeft", "LeftLowerArm" },
            { "SinCuffRight", "RightLowerArm" },
            { "SinMantle", "Chest" },
            { "SinBelt", "Hips" },
            { "SinStaff", "LeftHand" },
            { "PauldronLeft", "LeftShoulder" },
            { "PauldronRight", "RightShoulder" },
            { "Net", "RightShoulder" },
            { "BrotherBand", "LeftUpperArm" },
            // Оберег цветом греха — ворот на плечах (wear.py, «charm»).
            { "Charm", "Chest" },

            { "Flasks", "Spine" },
            { "Tabard", "Spine" },

            // Оружие — в правом кулаке, щит — на левом предплечье
            // (Tools/blender/wear.py, «оружие»).
            { "Sword", "RightHand" },
            { "Dagger", "RightHand" },
            { "Axe", "RightHand" },
            { "Club", "RightHand" },
            { "Shovel", "RightHand" },        // лопата Марги Копателя (26.10)
            { "Shield", "LeftLowerArm" },
            // Катана Греховода — со стойки у входа в шатёр (WeaponPickup).
            { "Katana", "RightHand" },
            { "KatanaStowed", "Hips" },
            { "KatanaSaya", "Hips" },

            // Убранное оружие и ножны — на тазу (wear.py, «в ножнах»);
            // в руке или в ножнах — показывает Armament.
            { "SwordStowed", "Hips" },
            { "DaggerStowed", "Hips" },
            { "AxeStowed", "Hips" },
            { "ClubStowed", "Hips" },
            { "ShovelStowed", "Chest" },      // лопата за спиной, не на тазу: длинная (26.10)
            { "Scabbard", "Hips" },
            { "DaggerSheath", "Hips" },
        };

        /// <summary>
        /// Что у воина в руке — словом из снаряжения: надетое оружие
        /// (<see cref="Warrior.Worn"/>) по имени вещи. Не узнали —
        /// null, и в руке остаётся оружие его ремесла.
        ///
        /// По имени, а не по полю вещи: у вещи нет «вида оружия»,
        /// а заводить его ради облика значило бы менять вещи, запись
        /// и обмен ради того, что видно глазом. Трофей Марги —
        /// «Топор с новым топорищем» — становится топором в руке.
        /// </summary>
        public static string WeaponOf(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return null;
            string n = itemName.ToLowerInvariant();

            if (n.Contains("лук") || n.Contains("арбалет")) return "Bow";
            if (n.Contains("топор") || n.Contains("секир")) return "Axe";
            if (n.Contains("меч") || n.Contains("клинок") || n.Contains("сабл")) return "Sword";
            if (n.Contains("нож") || n.Contains("кинжал") || n.Contains("стилет")) return "Dagger";
            if (n.Contains("дубин") || n.Contains("палиц") || n.Contains("булав") || n.Contains("молот"))
                return "Club";
            if (n.Contains("лопат") || n.Contains("заступ")) return "Shovel";
            return null;
        }

        /// <summary>
        /// Оружие по ремеслу — то, с чем воин пришёл, если в руке нет
        /// ничего из снаряжения. Слово автора (`23-PROMPTS.md` §2):
        /// оружие — слот класса, а не тела.
        /// </summary>
        private static string TradeWeapon(Trade trade)
        {
            switch (trade)
            {
                case Trade.Hunter:    return "Axe";
                case Trade.Peasant:   return "Club";
                case Trade.Archer:    return "Dagger";
                case Trade.Alchemist: return "Dagger";
                case Trade.Mage:      return null;        // руки для книги и огня
                default:              return "Sword";
            }
        }

        /// <summary>Носит ли кто-нибудь такую часть. Спрашивает проверка.</summary>
        public static bool Knows(string item) => item != null && Worn.ContainsKey(item);

        /// <summary>
        /// Одеть тело. Зовётся из <see cref="WarriorLook.Build"/> сразу
        /// после того, как модель встала: раньше костей ещё нет, позже
        /// воин уже показан игроку голым.
        /// </summary>
        public static void Dress(GameObject model, Warrior warrior, DemoOutfit outfit = null)
        {
            if (model == null || (warrior == null && outfit?.Civilian != true)) return;

            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin == null || skin.sharedMesh == null) return;

            var bones = skin.bones;
            var binds = skin.sharedMesh.bindposes;
            if (bones == null || binds == null || bones.Length != binds.Length) return;

            string shell = ShellOf(skin);
            if (outfit?.Coat is { } coat)
                DyeCoat(skin, coat);
            else if (warrior != null && warrior.TryGetComponent<EventGuard>(out var guard) && guard.Bandit != null)
                DyeCoat(skin, guard.Bandit.Coat);

            GameObject inHand = null, stowed = null;
            foreach (var item in For(warrior, outfit))
            {
                var worn = Put(item, shell, bones, binds, null, skin);
                if (worn == null) continue;
                if (item == "Charm" && warrior != null && warrior.Soul != null)
                    Tint(worn, "Charm", SinPalette.Of(warrior.Soul.Sin));
                if (Hands.Contains(item)) inHand = worn;
                else if (item.EndsWith(StowedSuffix)) stowed = worn;
            }

            // Оружие есть — его можно доставать и убирать. В начале оно
            // в ножнах: лагерь не воюет (решает дальше WarriorAnimation).
            if (inHand != null)
                model.AddComponent<Armament>().Bind(inHand, stowed, drawn: false);
        }

        // Красим только сукно куртки. У штанов свой слот Cloth Dark, у глаз — SinEyes.
        private static void DyeCoat(SkinnedMeshRenderer skin, (byte R, byte G, byte B) coat)
        {
            var slots = skin.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                var mat = slots[i];
                if (mat == null || (mat.name != "Cloth" && !mat.name.StartsWith("Cloth ("))) continue;
                var (r, g, b) = coat;
                var block = new MaterialPropertyBlock();
                skin.GetPropertyBlock(block, i);
                block.SetColor(mat.HasProperty("_BaseColor") ? "_BaseColor" : "_Color",
                               new Color32(r, g, b, 255));
                skin.SetPropertyBlock(block, i);
            }
        }

        /// <summary>Оружие в руке — то, что уходит в ножны (<see cref="Armament"/>).</summary>
        private static readonly HashSet<string> Hands = new() { "Sword", "Dagger", "Axe", "Club", "Katana", "Shovel" };

        /// <summary>Та же вещь в ножнах — имя оружия с этим хвостом.</summary>
        private const string StowedSuffix = "Stowed";

        /// <summary>
        /// К оружию в руке — оно же в ножнах на тазу и сами ножны
        /// (меч и кинжал; топор и дубина висят на поясе без ножен).
        /// </summary>
        private static IEnumerable<string> Carried(string weapon)
        {
            if (weapon == null) yield break;
            yield return weapon;
            yield return weapon + StowedSuffix;
            if (weapon == "Sword") yield return "Scabbard";
            else if (weapon == "Dagger") yield return "DaggerSheath";
        }

        /// <summary>
        /// Какой оболочке принадлежит тело — по имени его меша:
        /// <c>bodies.py</c> называет меш «SkeletonMesh», «ZombieMesh».
        /// По этому имени ищется папка своих вещей. Не то имя — вещи
        /// берутся общие, как было до своих; проверяет соответствие
        /// папок и тел <c>ModelCheck</c>.
        /// </summary>
        public static string ShellOf(SkinnedMeshRenderer skin)
        {
            if (skin == null || skin.sharedMesh == null) return "";

            string name = skin.sharedMesh.name;
            return name.EndsWith("Mesh") ? name.Substring(0, name.Length - 4) : name;
        }

        /// <summary>
        /// Надеть одну вещь на уже собранную модель — снаружи, не через
        /// <see cref="For"/>. Нужен Греховоду: он не проходит по правилам
        /// ремесла и легенды (их считает <see cref="For"/> для обычных
        /// воинов), а вещь ему нужна одна и та же всегда, и своего цвета
        /// (<c>tint</c>) — единственное исключение из общей палитры
        /// (`23-PROMPTS.md` §2).
        /// </summary>
        public static GameObject Wear(GameObject model, string item, Color? tint = null)
            => Wear(model, item, tint, includeInactive: false);

        // Build a disposable visual atomically before enabling its whole root.
        internal static GameObject WearStaged(GameObject model, string item)
            => Wear(model, item, tint: null, includeInactive: true);

        private static GameObject Wear(GameObject model, string item, Color? tint, bool includeInactive)
        {
            if (model == null) return null;

            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(includeInactive);
            if (skin == null || skin.sharedMesh == null) return null;

            var bones = skin.bones;
            var binds = skin.sharedMesh.bindposes;
            if (bones == null || binds == null || bones.Length != binds.Length) return null;

            return Put(item, ShellOf(skin), bones, binds, tint, skin);
        }

        /// <summary>Перекрасить всё, что рендерится под этим объектом. Через
        /// <c>.material</c> (не <c>.sharedMaterial</c>): иначе покраска одного
        /// воина перекрасила бы всех, кто носит ту же деталь гардероба.</summary>
        /// <summary>
        /// Покрасить один материал по имени — «Skin», «Cloth», «Eye».
        ///
        /// Нужно для лица Греховода: под капюшоном у него тьма, а не
        /// кожа, но руки и одежда при этом свои. Красить всё разом
        /// (<see cref="Tint(GameObject, Color)"/>) тут нельзя — пропадёт
        /// и разница между тканью и кожей, и свет в глазах.
        /// </summary>
        public static void Tint(GameObject go, string slot, Color color, float glow = 0f)
        {
            if (go == null || string.IsNullOrEmpty(slot)) return;

            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;
                bool touched = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.StartsWith(slot)) continue;

                    mats[i].color = color;
                    touched = true;

                    if (glow <= 0f || !mats[i].HasProperty("_EmissionColor")) continue;

                    mats[i].EnableKeyword("_EMISSION");
                    mats[i].SetColor("_EmissionColor", color * glow);
                }

                if (touched) r.materials = mats;
            }
        }

        /// <summary>
        /// Сделать материал матовым: без блика и без отражения неба.
        ///
        /// Нужно тени Греховода. Тьма, которая блестит, читается не тьмой,
        /// а чёрным лаком — шлемом: так и вышло 27 сентября, когда огонь
        /// греха вынесли перед лицом (<see cref="SinEyes"/>), и он лёг
        /// бликом на тень под капюшоном. Автор: «почини голову Греховода».
        /// </summary>
        public static void Matte(GameObject go, string slot)
        {
            if (go == null || string.IsNullOrEmpty(slot)) return;

            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;
                bool touched = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.StartsWith(slot)) continue;

                    if (mats[i].HasProperty("_Smoothness")) mats[i].SetFloat("_Smoothness", 0f);
                    if (mats[i].HasProperty("_Glossiness")) mats[i].SetFloat("_Glossiness", 0f);
                    if (mats[i].HasProperty("_Metallic")) mats[i].SetFloat("_Metallic", 0f);
                    touched = true;
                }

                if (touched) r.materials = mats;
            }
        }

        /// <summary>
        /// Материалы пустоты — их общая покраска не трогает: дно глазниц
        /// и ноздри («Hollow»), изнанка капюшона («Dark»), тень под ним
        /// («Void»). Багровый Греховод до 27 сентября красился целиком,
        /// с пустотой вместе, — и у нового черепа не осталось бы ни одной
        /// глазницы, а капюшон светился бы изнутри.
        /// </summary>
        private static readonly string[] Hollows = { "Hollow", "Dark", "Void" };

        public static void Tint(GameObject go, Color color)
        {
            if (go == null) return;

            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || System.Array.Exists(Hollows, h => mats[i].name.StartsWith(h)))
                        continue;
                    mats[i].color = color;
                }
                r.materials = mats;
            }
        }

        private static GameObject Put(string item, string shell, Transform[] bones, Matrix4x4[] binds,
                                      Color? tint, SkinnedMeshRenderer skin = null)
        {
            if (!Worn.TryGetValue(item, out var boneName)) return null;

            int index = -1;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && bones[i].name == boneName) { index = i; break; }

            if (index < 0) return null;

            // Своя вещь оболочки — прежде общей (см. заголовок класса).
            var prefab = string.IsNullOrEmpty(shell)
                ? null
                : Resources.Load<GameObject>(Folder + shell + "/" + item);
            if (prefab == null) prefab = Resources.Load<GameObject>(Folder + item);
            if (prefab == null)
            {
                if (_toldAboutMissing) return null;
                _toldAboutMissing = true;

                Debug.Log($"[ГАРДЕРОБ] Части нет ({Folder}{item}) — воины идут "
                        + "без неё. Это не поломка: соберите Tools/blender/wear.py.");
                return null;
            }

            var worn = Object.Instantiate(prefab, bones[index]);
            worn.name = item;

            // Матрица привязки переводит координаты тела в координаты кости.
            // Предмет собран в координатах тела — значит это ровно то
            // преобразование, которого ему не хватает.
            var m = binds[index];
            worn.transform.localPosition = m.GetColumn(3);
            worn.transform.localRotation = m.rotation;
            worn.transform.localScale = m.lossyScale;

            // <b>Здесь ничего не домножается — и это не упущение.</b>
            //
            // Предмет, поставленный прямо в сцену, обязан сохранить
            // масштаб и поворот корня модели: ими Unity выравнивает
            // сантиметры файла и ось Z Blender. Вещь на кости — не
            // обязана: тело пришло из того же Blender, и его костяк уже
            // несёт тот же множитель. Замер 20 сентября: кость Head
            // у Греховода имеет общий масштаб 160 — сотня от единиц файла
            // и 1,6 роста воина.
            //
            // 19 сентября я домножил здесь ещё на сто, рассудив по
            // предметам, — и скол черепа уехал на сто пятьдесят два метра
            // от головы. Поймала это дымовая проверка, которая мерит
            // расстояние от надетого до его кости: глазами такое не
            // увидеть, потому что уехавшее просто исчезает из кадра.

            // Мягкая вещь гнётся вместе с телом — жёсткая копия уступает ей место.
            if (Soft.Contains(item) && skin != null)
            {
                var soft = Soften(worn, index, bones, binds, skin);
                if (soft != null) worn = soft;
            }

            if (tint.HasValue) Tint(worn, tint.Value);

            return worn;
        }

        /// <summary>
        /// Вещи, которые гнутся с телом, а не висят на одной кости. Облачение Греховода
        /// (автор, 08.11: «одежда Греховода — кусочная»): семь жёстких кусков на шести
        /// костях расходились на плечах и локтях; одна ткань с весами костей — нет.
        /// </summary>
        private static readonly HashSet<string> Soft = new() { "SinGarment" };

        /// <summary>Мягкий меш — один на пару «вещь, тело»: у всех Греховодов и судей он тот же.</summary>
        private static readonly Dictionary<(int, int), Mesh> SoftMeshes = new();

        private static bool _toldAboutHard;

        /// <summary>
        /// Превратить надетую жёсткую вещь в мягкую: те же вершины в пространстве меша тела
        /// и веса его костей. Часть ткани записана в UV (<c>wear.py</c>, <c>cloth_sheet</c>):
        /// u = 0 ряса и 3 накидка — по высоте: таз, поясница, грудь; 1 и 2 — левый и правый
        /// рукав: грудь у плеча, плечо до локтя, предплечье дальше. Стыки — плавные,
        /// по три сантиметра роста в обе стороны: на стыке ткань тянется, а не рвётся.
        /// Не вышло (меш не читается) — вещь остаётся жёсткой, как было.
        /// </summary>
        private static GameObject Soften(GameObject worn, int index, Transform[] bones, Matrix4x4[] binds,
                                         SkinnedMeshRenderer skin)
        {
            var mf = worn.GetComponentInChildren<MeshFilter>();
            var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
            if (mf == null || mr == null || mf.sharedMesh == null) return null;
            var src = mf.sharedMesh;
            if (!src.isReadable)
            {
                if (!_toldAboutHard)
                {
                    _toldAboutHard = true;
                    Debug.LogWarning($"[ГАРДЕРОБ] {worn.name}: меш не читается (isReadable) — вещь осталась жёсткой. См. WearImport.");
                }
                return null;
            }

            var key = (src.GetInstanceID(), skin.sharedMesh.GetInstanceID());
            if (!SoftMeshes.TryGetValue(key, out var mesh) || mesh == null)
            {
                // Вершина вещи → пространство меша тела: обратная привязка кости, на которой висит.
                var toBody = binds[index].inverse * bones[index].worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var normalTo = toBody.inverse.transpose;
                var v = src.vertices;
                var n = src.normals;
                var uv = src.uv;
                for (int i = 0; i < v.Length; i++) v[i] = toBody.MultiplyPoint3x4(v[i]);
                for (int i = 0; i < n.Length; i++) n[i] = normalTo.MultiplyVector(n[i]).normalized;

                mesh = new Mesh { name = src.name + " мягкая" };
                if (v.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.vertices = v;
                if (n.Length == v.Length) mesh.normals = n;
                if (uv.Length == v.Length) mesh.uv = uv;
                mesh.subMeshCount = src.subMeshCount;
                for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(src.GetTriangles(s), s);
                mesh.boneWeights = Weigh(v, uv, bones, binds);
                mesh.bindposes = binds;
                mesh.RecalculateBounds();
                SoftMeshes[key] = mesh;
            }

            // Под мешем тела, а не рядом: кто ищет тело через GetComponentInChildren,
            // найдёт его раньше — сам объект проверяется прежде детей.
            var go = new GameObject(worn.name);
            go.transform.SetParent(skin.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = skin.rootBone;
            smr.sharedMaterials = mr.sharedMaterials;
            smr.shadowCastingMode = mr.shadowCastingMode;
            smr.receiveShadows = mr.receiveShadows;
            var bounds = skin.localBounds;
            bounds.Expand(bounds.size.magnitude * 0.3f);
            smr.localBounds = bounds;

            worn.SetActive(false);
            if (Application.isPlaying) Object.Destroy(worn);
            else Object.DestroyImmediate(worn);
            return go;
        }

        /// <summary>Веса костей по части ткани (u) и месту вершины; суставы — из матриц привязки.</summary>
        private static BoneWeight[] Weigh(Vector3[] v, Vector2[] uv, Transform[] bones, Matrix4x4[] binds)
        {
            int Find(string name)
            {
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null && bones[i].name == name) return i;
                return -1;
            }
            Vector3 Joint(int i) => i < 0 ? Vector3.zero : binds[i].inverse.MultiplyPoint3x4(Vector3.zero);
            float Smooth(float a, float b, float x) { float k = Mathf.Clamp01((x - a) / (b - a)); return k * k * (3f - 2f * k); }

            int hips = Find("Hips"), spine = Find("Spine"), chest = Find("Chest"), neck = Find("Neck");
            int[] upper = { Find("LeftUpperArm"), Find("RightUpperArm") };
            int[] lower = { Find("LeftLowerArm"), Find("RightLowerArm") };
            var hipsJ = Joint(hips);
            var axis = Joint(neck) - hipsJ;
            // Единица — рост тела: от таза до шеи у скелета 0,319 роста (bodies.py).
            float unit = Mathf.Max(1e-5f, axis.magnitude / 0.319f);
            var up = axis.normalized;
            float hs = Vector3.Dot(Joint(spine) - hipsJ, up) / unit;
            float hc = Vector3.Dot(Joint(chest) - hipsJ, up) / unit;

            var weights = new BoneWeight[v.Length];
            var pick = new List<(int bone, float w)>(3);
            for (int i = 0; i < v.Length; i++)
            {
                pick.Clear();
                int part = uv.Length == v.Length ? Mathf.RoundToInt(uv[i].x) : 0;
                if ((part == 1 || part == 2) && upper[part - 1] >= 0 && lower[part - 1] >= 0)
                {
                    var a = Joint(upper[part - 1]);
                    var e = Joint(lower[part - 1]);
                    var dir = (e - a).normalized;
                    float along = Vector3.Dot(v[i] - a, dir) / unit;
                    float elbow = (e - a).magnitude / unit;
                    float f = Smooth(-0.02f, 0.03f, along);
                    float k = Smooth(elbow - 0.03f, elbow + 0.03f, along);
                    pick.Add((chest, 1f - f));
                    pick.Add((upper[part - 1], f * (1f - k)));
                    pick.Add((lower[part - 1], f * k));
                }
                else
                {
                    float h = Vector3.Dot(v[i] - hipsJ, up) / unit;
                    float a = Smooth(hs - 0.03f, hs + 0.03f, h);
                    float c = Smooth(hc - 0.03f, hc + 0.03f, h);
                    pick.Add((hips, 1f - a));
                    pick.Add((spine, a * (1f - c)));
                    pick.Add((chest, a * c));
                }
                pick.RemoveAll(x => x.bone < 0 || x.w <= 1e-4f);
                if (pick.Count == 0) pick.Add((Mathf.Max(0, spine), 1f));
                pick.Sort((x, y) => y.w.CompareTo(x.w));
                float sum = 0f;
                foreach (var x in pick) sum += x.w;
                var bw = new BoneWeight();
                bw.boneIndex0 = pick[0].bone; bw.weight0 = pick[0].w / sum;
                if (pick.Count > 1) { bw.boneIndex1 = pick[1].bone; bw.weight1 = pick[1].w / sum; }
                if (pick.Count > 2) { bw.boneIndex2 = pick[2].bone; bw.weight2 = pick[2].w / sum; }
                weights[i] = bw;
            }
            return weights;
        }

        /// <summary>
        /// Что надето на этом воине. Порядок перечисления постоянный:
        /// сперва ремесло, потом знаки положения, потом личное.
        /// </summary>
        public static IEnumerable<string> For(Warrior warrior, DemoOutfit outfit = null)
        {
            if (outfit != null)
            {
                foreach (var piece in outfit.Pieces) yield return piece;
                // Мирным не выдаём оружие. Скелету оставляем оберег, сколы
                // и снаряжение обычной оболочки ниже.
                if (outfit.Civilian) yield break;
                if (outfit.Shell == ShellType.Golem) yield break;
                if (outfit.Shell == ShellType.Living && warrior != null)
                {
                    string weapon = WeaponOf(warrior.Worn(Inventory.GearSlot.Weapon)?.Name)
                        ?? outfit.DefaultWeapon;
                    foreach (var part in Carried(weapon)) yield return part;
                    yield break;
                }
            }
            if (warrior == null) yield break;

            // Греховод одевается сам (SinbinderPlayer.BuildBody). Через общие
            // правила он получал меч ремесла «по умолчанию» — розовый прут
            // поперёк посоха на портрете 22 октября. Меч он поднимет сам.
            if (warrior is SinbinderPlayer) yield break;

            // Жители «Перетягивания» — живые и мёртвые: до 29.10 живые шли охотниками Ордена (капюшон, колчан,
            // топор), а мёртвые без ремесла — голым костяком, и деревня была на одно лицо (автор, 28.10: «все
            // воины очень похожи друг на друга»; кадры поля 29.10 — три одинаковых скелета). Своё — по имени,
            // без жребия: голова, плечи, что в руках. Ремесло, если есть, — своё, ниже.
            var trade0 = warrior.Soul != null ? warrior.Soul.Trade : Trade.None;
            if (Lords.Active && warrior.Team == Team.Neutral && trade0 == Trade.None
                && warrior.Shell != ShellType.Golem && warrior.Shell != ShellType.Ghost)
            {
                int s = Stamp(warrior.Soul != null ? warrior.Soul.Name : warrior.DisplayName);
                string head = (s % 5) switch { 0 => "StrawHat", 1 => "Hood", 2 => "WideHat", _ => null };
                if (head != null) yield return head;
                if (s / 5 % 3 == 0) yield return "Cloak";
                if (s / 15 % 6 == 0) yield return "Flasks";
                else if (s / 15 % 6 == 1) yield return "Quiver";
                if (warrior.Reputation != null && warrior.Reputation.LegendaryUnlocked)
                {
                    yield return "Cloak";
                    yield return "LegendBanner";
                }
                string tool = (s / 90 % 6) switch { 0 => "Shovel", 1 => "Club", 2 => "Axe", 3 => "Dagger", 4 => "Sword", _ => null };
                if (tool != null) foreach (var part in Carried(tool)) yield return part;
                if (warrior.Soul != null && warrior.Shell != ShellType.Living) yield return "Charm";
                yield break;
            }

            // Живые: охотники узнаются по чину — ремеслу души. До 16 октября —
            // по имени, которое и было видом («Ловчий»); теперь имя своё
            // («Дитмар»), а вид в душе. Четыре вида, и каждый отличим сверху.
            if (warrior.Shell == ShellType.Living)
            {
                var rank = warrior.Soul != null ? warrior.Soul.Trade : Trade.None;

                // Оружие вида — последним: сверху его видно после головы
                // и плеч, и так же его и перечисляем.
                string held;
                var bandit = warrior.GetComponent<EventGuard>()?.Bandit;
                if (bandit != null)
                {
                    yield return "BanditMask";
                    foreach (var piece in bandit.Pieces) yield return piece;
                    held = bandit.Weapon;
                }
                else if (rank == Trade.Inquisitor)
                {
                    yield return "InquisitorCap";
                    yield return "Tabard";
                    yield return "PauldronLeft";
                    yield return "PauldronRight";
                    yield return "Shield";
                    held = "Sword";
                }
                else if (rank == Trade.Tracker)
                {
                    yield return "Hood";
                    yield return "Cloak";
                    held = "Dagger";
                }
                else if (rank == Trade.Catcher)
                {
                    yield return "WideHat";
                    yield return "Net";
                    held = "Club";
                }
                else
                {
                    yield return "Hood";
                    yield return "Quiver";
                    held = "Axe";
                }

                // Легенда Ордена — в длинном плаще поверх своего: сверху
                // это шире плеч, и её видно в строю раньше, чем лицо.
                // Ростом она выше прочих (HunterSquadSpawner).
                if (bandit == null && rank != Trade.Tracker && warrior.Reputation != null
                    && warrior.Reputation.LegendaryUnlocked)
                    yield return "Cloak";
                if (warrior.Reputation != null && warrior.Reputation.LegendaryUnlocked)
                    yield return "LegendBanner";

                foreach (var part in Carried(WeaponOf(warrior.Worn(Inventory.GearSlot.Weapon)?.Name) ?? held))
                    yield return part;
                yield break;
            }

            // Мёртвые: ремесло — врождённое и не меняется никогда
            // (22-LOOK.md §2), поэтому с него и начинаем.
            var trade = warrior.Soul != null ? warrior.Soul.Trade : Trade.None;

            switch (trade)
            {
                case Trade.Hunter:    yield return "Hood"; yield return "Quiver"; break;
                case Trade.Peasant:   yield return "StrawHat"; break;
                case Trade.Archer:    yield return "Bow"; break;
                case Trade.Alchemist: yield return "Flasks"; break;
                case Trade.Mage:      yield return "Hood"; yield return "Cloak"; break;

                // Поднятый из охотника носит свой чин и в скелете: ремесло
                // врождённое (выше) — и Орден из души не вытравить.
                case Trade.OrderHunter: yield return "Hood"; yield return "Quiver"; break;
                case Trade.Tracker:     yield return "Hood"; yield return "Cloak"; break;
                case Trade.Inquisitor:  yield return "InquisitorCap"; yield return "Tabard"; break;
                case Trade.Catcher:     yield return "WideHat"; break;
            }

            // Легенду видно первой: плащ из вороньих перьев — вещь
            // плечевая, и сверху опознаётся мгновенно (23-PROMPTS.md §3).
            if (warrior.Reputation != null && warrior.Reputation.LegendaryUnlocked)
            {
                yield return "RavenMantle";
                yield return "Circlet";
                // Автор, 21 октября, п. 12: «легенды слабо выделяются». Флажок
                // за спиной — сверху виден первым; огоньки в глазницах горят
                // грехом (SinEyes красит материал «Eye») — вблизи.
                yield return "LegendBanner";
                if (warrior.Shell == ShellType.Skeleton) yield return "LegendEyes";
            }

            // Оберег: ворот, вышитый цветом греха (суд облачной 22 октября,
            // 28-ORDERS §8.1). Грех читается сверху — внутри мира, а не
            // кольцом интерфейса. Под саваном призрака его не видно, а голем
            // — камень: на них не шьют.
            if (warrior.Soul != null && warrior.Shell != ShellType.Ghost && warrior.Shell != ShellType.Golem)
                yield return "Charm";

            // Братья по оружию — одна лента на двоих. Была бирюзовым
            // кубом над головой; стала вещью, которую носят.
            if (Brother(warrior)) yield return "BrotherBand";

            // Опытный: наплечник. Рост отличает его сбоку, наплечник —
            // сверху, где игрок и смотрит.
            if (SquadRoster.TryGet(warrior.DisplayName, out var member)
                && Leadership.IsExperienced(member.Leadership))
                yield return "PauldronLeft";

            // Личное: скол черепа. Механически не значит ничего и не должен
            // (22-LOOK.md §5) — он нужен, чтобы Кир отличался от Ждана.
            // Берётся из имени: имя не меняется, и скол всегда на том же
            // месте у того же воина.
            //
            // Только у скелета: скол — на кости черепа. С 1 октября у зомби
            // голова во плоти (`flesh.py`), и скол, сшитый по черепу,
            // висел над ней коробкой; у призрака черепа нет вовсе.
            if (warrior.Shell == ShellType.Skeleton && Marked(warrior.DisplayName)) yield return "Crack";

            // Оружие. Призрак не держит ничего: «бесплотный не может
            // взять — только смотреть, как берут другие» (bodies.py).
            // Остальные — надетое из снаряжения, а нет его — оружие
            // ремесла; легенда без ремесла — меч.
            // Голем — тоже: каменный кулак сам себе оружие, а его кисть
            // стоит не там, где кисть, по которой собрано оружие (wear.py).
            if (warrior.Shell != ShellType.Ghost && warrior.Shell != ShellType.Golem)
            {
                // В руке — то, что надето в «Оружии», и только оно (автор, 26.10: «даже у тех,
                // у кого нет оружия, — есть оружие в руках… нужно, чтобы то, что в руках, —
                // отображалось в руках»). Надето, но вид по имени не узнан — меч; не надето —
                // руки пусты. Исключение — лопата Копателя: примета прозвища, она его своя.
                var worn = warrior.Worn(Inventory.GearSlot.Weapon);
                string weapon = worn != null ? (WeaponOf(worn.Name) ?? "Sword")
                              : Digger(warrior) ? "Shovel" : null;
                foreach (var part in Carried(weapon)) yield return part;

                var off = warrior.Worn(Inventory.GearSlot.Offhand);
                if (off != null && off.Name != null && off.Name.ToLowerInvariant().Contains("щит"))
                    yield return "Shield";
            }
        }

        /// <summary>
        /// Копатель ли — по прозвищу в имени, а не по ремеслу: ремесло у Марги —
        /// крестьянин, как у Ю и Гурта, а лопата — его, не их. Имя не меняется,
        /// и лопата всегда у того же (22-LOOK.md §3: ни одного жребия).
        /// </summary>
        public static bool Digger(Warrior warrior)
            => warrior != null && warrior.DisplayName != null && warrior.DisplayName.Contains("Копатель");

        private static bool Brother(Warrior warrior)
        {
            var perks = warrior.Soul?.Memory?.NarrativePerks;
            return perks != null && perks.Exists(p => p.PerkName == "Брат по оружию");
        }

        /// <summary>
        /// Расколот ли череп у этого имени.
        ///
        /// Своя свёртка, а не <c>string.GetHashCode</c>: у того нет
        /// обещания одинаковости между запусками, и воин менял бы облик
        /// от загрузки к загрузке — ровно то, против чего вся система.
        /// </summary>
        private static bool Marked(string name) => (Stamp(name) % 3) == 0;

        /// <summary>
        /// Свёртка имени: одно и то же имя даёт одно и то же число
        /// в любом запуске.
        ///
        /// Своя, а не <c>string.GetHashCode</c>: у того нет обещания
        /// одинаковости между запусками, и воин менял бы облик
        /// от загрузки к загрузке — ровно то, против чего вся система
        /// (CLAUDE.md, «ничего случайного»).
        ///
        /// Публичная потому, что по ней разводят не только скол черепа:
        /// лагерь берёт отсюда же рост и сложение своих девятерых.
        /// Две свёртки в проекте разошлись бы, и разошлись бы молча.
        /// </summary>
        public static int Stamp(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;

            int sum = 0;
            foreach (char c in name) sum = (sum * 31 + c) & 0xFFFF;

            return sum;
        }
    }
}
