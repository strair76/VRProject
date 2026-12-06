using UnityEngine;
using UnityEditor;
using System.IO;

public class CapturePreviewWindow
{
    [MenuItem("Tools/Capture Floating Preview Window %#p")]
    static void Capture()
    {

        EditorWindow[] windows = Resources.FindObjectsOfTypeAll<EditorWindow>();
        EditorWindow previewWin = null;

        foreach (var win in windows)
        {

            if (win.titleContent.text == "Preview")
            {
                previewWin = win;
                break;
            }
        }

        if (previewWin == null)
        {
            Debug.LogWarning("Сначала открепите вкладку Preview (ПКМ по заголовку Preview -> Convert to Floating Window)!");
            return;
        }


        Rect rect = previewWin.position;
        float scale = EditorGUIUtility.pixelsPerPoint;
        int width = Mathf.RoundToInt(rect.width * scale);
        int height = Mathf.RoundToInt(rect.height * scale);


        Color[] pixels = UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(rect.position, width, height);

        Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.SetPixels(pixels);
        tex.Apply();


        string path = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.Desktop), "UnityPreview_" + System.DateTime.Now.ToString("HHmmss") + ".png");
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        Debug.Log("Скриншот окна Preview сохранен: " + path);
    }
}

