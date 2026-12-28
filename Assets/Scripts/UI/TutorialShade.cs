using UnityEngine;
using UnityEngine.UI;

// One mesh for the four sides of the spotlight. A larger area may be visible than clickable.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class TutorialShade : MaskableGraphic
{
    private Rect window;
    [System.NonSerialized] public RectTransform passThrough, alternate;

    public void SetWindow(Rect area)
    {
        if (window == area) return;
        window = area;
        SetVerticesDirty();
    }

    public override bool Raycast(Vector2 point, Camera camera)
    {
        if (alternate && RectTransformUtility.RectangleContainsScreenPoint(alternate, point, camera)) return false;
        return !passThrough || !passThrough.gameObject.activeInHierarchy ||
            !RectTransformUtility.RectangleContainsScreenPoint(passThrough, point, camera);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r = rectTransform.rect;
        if (window.width <= 0) { Quad(mesh, r.xMin, r.yMin, r.xMax, r.yMax); return; }
        float l = Mathf.Clamp(window.xMin, r.xMin, r.xMax), b = Mathf.Clamp(window.yMin, r.yMin, r.yMax);
        float h = Mathf.Clamp(window.yMax, r.yMin, r.yMax), a = Mathf.Clamp(window.xMax, r.xMin, r.xMax);
        Quad(mesh, r.xMin, r.yMin, r.xMax, b);
        Quad(mesh, r.xMin, h, r.xMax, r.yMax);
        Quad(mesh, r.xMin, b, l, h);
        Quad(mesh, a, b, r.xMax, h);
    }

    private void Quad(VertexHelper mesh, float x, float y, float right, float top)
    {
        if (right <= x || top <= y) return;
        int n = mesh.currentVertCount;
        mesh.AddVert(new Vector3(x,y), color, Vector2.zero);
        mesh.AddVert(new Vector3(x,top), color, Vector2.zero);
        mesh.AddVert(new Vector3(right,top), color, Vector2.zero);
        mesh.AddVert(new Vector3(right,y), color, Vector2.zero);
        mesh.AddTriangle(n,n+1,n+2);
        mesh.AddTriangle(n,n+2,n+3);
    }
}
