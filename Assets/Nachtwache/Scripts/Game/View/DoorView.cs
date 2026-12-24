using Nachtwache.Core;
using Nachtwache.Core.Map;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>Animated door. Styles: door (hinged), portal (hinged, heavy, sealed), gate (rises), bookshelf/panel (slide).</summary>
    public sealed class DoorView : MonoBehaviour
    {
        public Door Door;
        public bool Open;
        public bool Locked;
        private Transform _moving;
        private float _t;          // 0 closed .. 1 open (animated)
        private Vector3 _closedPos, _openPos;
        private float _openAngle;
        private bool _hinged;
        private GameObject _seal;
        private float _shake;

        public Vector3 Center => new Vector3(Door.CX, GameConst.FloorY(Door.Storey) + 1.2f, Door.CZ);

        public static DoorView Create(MapData map, Door d, Transform parent)
        {
            var go = new GameObject($"door_{d.Id}");
            go.transform.SetParent(parent, false);
            float y0 = GameConst.FloorY(d.Storey);
            go.transform.position = new Vector3(d.CX, y0, d.CZ);
            // local +X runs along the door panel, local Z is the passage direction
            go.transform.rotation = d.PassageAlongZ ? Quaternion.identity : Quaternion.Euler(0, 90, 0);
            var v = go.AddComponent<DoorView>();
            v.Door = d;
            v.Locked = d.Lock != null;
            v.Build(map);
            return v;
        }

        private void Build(MapData map)
        {
            var wood = Gfx.Lit("door_wood", new Color(0.50f, 0.37f, 0.30f), Gfx.Wood(), 0.25f);
            var brass = Gfx.Lit("brass", new Color(0.88f, 0.66f, 0.34f), Gfx.Brass(), 0.7f);
            var iron = Gfx.Lit("iron", new Color(0.42f, 0.42f, 0.44f), Gfx.Metal(), 0.45f);
            switch (Door.Style)
            {
                case "gate":
                {
                    _moving = new GameObject("gate").transform;
                    _moving.SetParent(transform, false);
                    for (int i = 0; i < 7; i++)
                        Shapes.Cyl(_moving, iron, new Vector3(-0.42f + i * 0.14f, 0, 0), 0.035f, 2.28f);
                    for (int j = 0; j < 3; j++)
                        Shapes.Box(_moving, iron, new Vector3(0, 0.25f + j * 0.85f, 0), new Vector3(0.96f, 0.05f, 0.05f));
                    _closedPos = Vector3.zero;
                    _openPos = new Vector3(0, 2.2f, 0);
                    break;
                }
                case "bookshelf":
                {
                    _moving = new GameObject("shelf").transform;
                    _moving.SetParent(transform, false);
                    var shelfWood = Gfx.Lit("shelf_wood", new Color(0.46f, 0.34f, 0.27f), Gfx.Wood(), 0.15f);
                    Shapes.Box(_moving, shelfWood, new Vector3(0, 0, 0.1f), new Vector3(0.98f, 2.28f, 0.5f));
                    AddBooks(_moving, 0.98f, 2.28f, -0.16f, 5);
                    AddBooks(_moving, 0.98f, 2.28f, 0.36f, 5, true);
                    _closedPos = Vector3.zero;
                    _openPos = new Vector3(0.95f, 0, 0);
                    break;
                }
                case "panel":
                {
                    _moving = new GameObject("panel").transform;
                    _moving.SetParent(transform, false);
                    var panel = Gfx.Lit("panel_wood", new Color(0.58f, 0.44f, 0.35f), Gfx.Wood(), 0.2f);
                    Shapes.Box(_moving, panel, new Vector3(0, 0, 0), new Vector3(0.98f, 2.28f, 0.12f));
                    for (int i = 0; i < 2; i++)
                        Shapes.Box(_moving, Gfx.Lit("panel_trim", new Color(0.42f, 0.31f, 0.25f), Gfx.Wood(), 0.2f), new Vector3(0, 0.2f + i * 1.05f, -0.07f), new Vector3(0.8f, 0.9f, 0.03f));
                    _closedPos = Vector3.zero;
                    _openPos = new Vector3(-0.95f, 0, 0);
                    break;
                }
                case "portal":
                {
                    // the portal spans neighbouring exit cells – hinge on the outer side
                    bool leftHalf = map.KindAt(Door.Storey, Door.X + 1, Door.Z) == CellKind.Exit;
                    var hinge = new GameObject("hinge").transform;
                    hinge.SetParent(transform, false);
                    float side = leftHalf ? -1 : 1;
                    hinge.localPosition = new Vector3(side * 0.48f, 0, 0);
                    _moving = hinge;
                    var leaf = Gfx.Lit("portal_wood", new Color(0.40f, 0.30f, 0.24f), Gfx.Wood(), 0.2f);
                    Shapes.Box(hinge, leaf, new Vector3(-side * 0.48f, 0, 0), new Vector3(0.96f, 2.85f, 0.12f));
                    for (int i = 0; i < 3; i++)
                        Shapes.Box(hinge, iron, new Vector3(-side * 0.48f, 0.3f + i * 1.0f, -0.07f), new Vector3(0.9f, 0.08f, 0.03f));
                    Shapes.Ball(hinge, brass, new Vector3(-side * 0.86f, 1.15f, -0.09f), 0.08f);
                    _hinged = true;
                    _openAngle = side * 105f;
                    // glowing seal while the curse holds
                    _seal = new GameObject("seal");
                    _seal.transform.SetParent(transform, false);
                    var sealMat = Gfx.Glow("seal", new Color(0.1f, 0f, 0f), new Color(0.9f, 0.08f, 0.05f) * 2.4f);
                    Shapes.Box(_seal.transform, sealMat, new Vector3(-side * 0.5f, 1.2f, -0.1f), new Vector3(0.05f, 0.5f, 0.02f), new Vector3(0, 0, 35));
                    Shapes.Box(_seal.transform, sealMat, new Vector3(-side * 0.5f, 1.2f, -0.1f), new Vector3(0.05f, 0.5f, 0.02f), new Vector3(0, 0, -35));
                    break;
                }
                default:
                {
                    var hinge = new GameObject("hinge").transform;
                    hinge.SetParent(transform, false);
                    hinge.localPosition = new Vector3(-0.44f, 0, 0);
                    _moving = hinge;
                    Shapes.Box(hinge, wood, new Vector3(0.44f, 0.01f, 0), new Vector3(0.88f, 2.26f, 0.05f));
                    Shapes.Box(hinge, wood, new Vector3(0.44f, 0.35f, -0.03f), new Vector3(0.7f, 0.65f, 0.02f));
                    Shapes.Box(hinge, wood, new Vector3(0.44f, 1.2f, -0.03f), new Vector3(0.7f, 0.85f, 0.02f));
                    Shapes.Ball(hinge, brass, new Vector3(0.8f, 1.05f, -0.05f), 0.06f);
                    Shapes.Ball(hinge, brass, new Vector3(0.8f, 1.05f, 0.05f), 0.06f);
                    _hinged = true;
                    _openAngle = -100f;
                    break;
                }
            }
        }

        private static void AddBooks(Transform parent, float w, float h, float z, int rows, bool back = false)
        {
            var rnd = new System.Random(parent.GetInstanceID());
            Color[] cols = { new Color(0.35f, 0.08f, 0.06f), new Color(0.1f, 0.2f, 0.12f), new Color(0.15f, 0.12f, 0.25f), new Color(0.4f, 0.3f, 0.15f), new Color(0.2f, 0.15f, 0.1f) };
            for (int r = 0; r < rows; r++)
            {
                float y = 0.08f + r * (h - 0.1f) / rows;
                float x = -w / 2f + 0.04f;
                while (x < w / 2f - 0.08f)
                {
                    float bw = 0.04f + (float)rnd.NextDouble() * 0.05f;
                    float bh = 0.25f + (float)rnd.NextDouble() * 0.12f;
                    var m = Gfx.Lit("book" + rnd.Next(cols.Length), cols[rnd.Next(cols.Length)] * 1.25f, Gfx.BookCloth(), 0.35f);
                    Shapes.Box(parent, m, new Vector3(x + bw / 2f, y, back ? z : z), new Vector3(bw, bh, 0.2f)).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    x += bw + 0.005f;
                }
            }
        }

        public void SetState(bool open, bool locked)
        {
            Open = open;
            Locked = locked;
        }

        public void Rattle() => _shake = 0.5f;

        public void SnapToState() => _t = Open ? 1f : 0f;

        private void Update()
        {
            float speed = Door.Style == "gate" ? 0.6f : Door.Style == "bookshelf" || Door.Style == "panel" ? 0.5f : 2.6f;
            _t = Mathf.MoveTowards(_t, Open ? 1f : 0f, Time.deltaTime * speed);
            float e = _t * _t * (3f - 2f * _t);
            if (_hinged)
            {
                float wobble = _shake > 0 ? Mathf.Sin(Time.time * 70f) * 2.5f * _shake : 0f;
                _moving.localRotation = Quaternion.Euler(0, _openAngle * e + wobble, 0);
            }
            else
            {
                Vector3 wob = _shake > 0 ? new Vector3(Mathf.Sin(Time.time * 60f) * 0.02f * _shake, 0, 0) : Vector3.zero;
                _moving.localPosition = Vector3.Lerp(_closedPos, _openPos, e) + wob;
            }
            if (_shake > 0) _shake -= Time.deltaTime;
            if (_seal != null && _seal.activeSelf != Locked) _seal.SetActive(Locked);
        }
    }
}
