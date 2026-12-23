using Nachtwache.Core;
using Nachtwache.Core.Net;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>World item (key, fuse, fragment, battery, salt). Faint glint so it can be found with a flashlight.</summary>
    public sealed class ItemView : MonoBehaviour
    {
        public WorldItem Item;
        private Material _glint;
        private Color _glintColor;
        private Transform _model;
        private float _phase;

        public Vector3 Point => transform.position + Vector3.up * 0.08f;

        public static ItemView Create(WorldItem item, Transform parent)
        {
            var go = new GameObject($"item_{item.Id}_{item.Type}");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<ItemView>();
            v.Build(item);
            v.Apply(item);
            return v;
        }

        public void Apply(WorldItem item)
        {
            Item = item;
            transform.position = new Vector3(item.X, item.Y + 0.01f, item.Z);
        }

        private void Build(WorldItem item)
        {
            _phase = Random.value * 10f;
            _model = new GameObject("model").transform;
            _model.SetParent(transform, false);
            var info = Items.Get(item.Type);
            Color c = Gfx.Hex(info?.Color, Color.white);
            _glintColor = c * 0.35f;
            _glint = Gfx.GlowInstance("item_glint", c * 0.6f, _glintColor);
            var metal = Gfx.Lit("item_metal", c * 0.8f, null, 1f, 0.75f);
            switch (info?.Kind)
            {
                case ItemKind.Key:
                    Shapes.Part(_model, Shapes.CylinderMesh, _glint, new Vector3(0, 0.012f, -0.05f), new Vector3(0.06f, 0.008f, 0.06f), new Vector3(0, 0, 0), "bow");
                    Shapes.Box(_model, metal, new Vector3(0, 0.005f, 0.03f), new Vector3(0.015f, 0.012f, 0.13f));
                    Shapes.Box(_model, metal, new Vector3(0.015f, 0.005f, 0.085f), new Vector3(0.025f, 0.012f, 0.012f));
                    Shapes.Box(_model, metal, new Vector3(0.015f, 0.005f, 0.06f), new Vector3(0.02f, 0.012f, 0.012f));
                    _model.localRotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
                    break;
                case ItemKind.Fuse:
                    Shapes.Cyl(_model, Gfx.Lit("ceramic", new Color(0.85f, 0.82f, 0.75f), null, 1f, 0.5f), new Vector3(0, 0.03f, 0), 0.06f, 0.1f, new Vector3(0, 0, 90));
                    Shapes.Cyl(_model, _glint, new Vector3(-0.06f, 0.03f, 0), 0.065f, 0.02f, new Vector3(0, 0, 90));
                    Shapes.Cyl(_model, _glint, new Vector3(0.06f, 0.03f, 0), 0.065f, 0.02f, new Vector3(0, 0, 90));
                    break;
                case ItemKind.Fragment:
                    _glintColor = c * 1.4f;
                    _glint = Gfx.GlowInstance("fragment", c * 0.5f, _glintColor);
                    Shapes.Part(_model, Shapes.CubeMesh, _glint, new Vector3(0, 0.14f, 0), new Vector3(0.08f, 0.2f, 0.04f), new Vector3(0, 0, 20), "shard");
                    Shapes.Part(_model, Shapes.CubeMesh, _glint, new Vector3(0.05f, 0.09f, 0), new Vector3(0.05f, 0.1f, 0.03f), new Vector3(0, 30, -25), "shard2");
                    var l = new GameObject("glow").AddComponent<Light>();
                    l.transform.SetParent(_model, false);
                    l.transform.localPosition = new Vector3(0, 0.3f, 0);
                    l.type = LightType.Point;
                    l.color = c;
                    l.range = 2.2f;
                    l.intensity = 0.8f;
                    l.shadows = LightShadows.None;
                    break;
                case ItemKind.Battery:
                    Shapes.Cyl(_model, Gfx.Lit("battery", new Color(0.12f, 0.12f, 0.12f), null, 1f, 0.5f), new Vector3(0, 0.025f, 0), 0.05f, 0.14f, new Vector3(0, 0, 90));
                    Shapes.Cyl(_model, _glint, new Vector3(0.05f, 0.025f, 0), 0.052f, 0.05f, new Vector3(0, 0, 90));
                    break;
                case ItemKind.Salt:
                    Shapes.Cyl(_model, Gfx.Lit("jar", new Color(0.5f, 0.55f, 0.55f), null, 1f, 0.9f), Vector3.zero, 0.12f, 0.16f);
                    Shapes.Cyl(_model, _glint, new Vector3(0, 0.005f, 0), 0.1f, 0.12f);
                    Shapes.Cyl(_model, Gfx.Lit("cork", new Color(0.5f, 0.38f, 0.25f)), new Vector3(0, 0.16f, 0), 0.08f, 0.04f);
                    break;
                default:
                    Shapes.Box(_model, _glint, Vector3.zero, new Vector3(0.1f, 0.1f, 0.1f));
                    break;
            }
        }

        private void Update()
        {
            // slow pulse of the glint
            float p = 0.6f + 0.4f * Mathf.Sin(Time.time * 2.2f + _phase);
            _glint.SetColor("_EmissionColor", Gfx.HdrForShader(_glintColor * p));
            if (Items.IsFragment(Item?.Type)) _model.localRotation = Quaternion.Euler(0, Time.time * 25f, 0);
        }
    }

    /// <summary>A readable note lying in the world.</summary>
    public sealed class NoteView : MonoBehaviour
    {
        public NoteState Note;
        public Vector3 Point => transform.position + Vector3.up * 0.05f;

        public static NoteView Create(NoteState n, Transform parent)
        {
            var go = new GameObject($"note_{n.Id}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(n.X, n.Y + 0.012f, n.Z);
            go.transform.rotation = Quaternion.Euler(90, Random.Range(0f, 360f), 0);
            var mat = n.Symbol != null
                ? Gfx.GlowInstance("note_symbol", new Color(0.85f, 0.8f, 0.68f), new Color(0.12f, 0.1f, 0.06f))
                : Gfx.GlowInstance("note", new Color(0.8f, 0.76f, 0.65f), new Color(0.06f, 0.05f, 0.03f));
            mat.mainTexture = Gfx.Paper();
            Shapes.Part(go.transform, Shapes.QuadMesh, mat, Vector3.zero, new Vector3(0.21f, 0.28f, 1f), Vector3.zero, "paper");
            var v = go.AddComponent<NoteView>();
            v.Note = n;
            return v;
        }
    }
}
