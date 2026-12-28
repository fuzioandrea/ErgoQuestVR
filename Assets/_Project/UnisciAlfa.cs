#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Strumento dell'editor (non entra nel gioco): unisce la texture del colore delle foglie
// e quella della trasparenza in un'unica PNG con il canale alfa. Lo shader Lit di URP
// usa quel canale per ritagliare la forma delle foglie (Alpha Clipping).
// Uso: nella finestra Project seleziona le due texture (una con "diff" e una con "alpha"
// nel nome), poi menu ErgoQuest > Unisci colore e trasparenza.
// La nuova PNG viene creata nella stessa cartella, con "_con_alfa" alla fine del nome.
public static class UnisciAlfa
{
    [MenuItem("ErgoQuest/Unisci colore e trasparenza")]
    static void Unisci()
    {
        Texture2D colore = null, alfa = null;
        foreach (Object o in Selection.objects)
        {
            Texture2D t = o as Texture2D;
            if (t == null) continue;
            string nome = t.name.ToLowerInvariant();
            if (nome.Contains("alpha")) alfa = t;
            else if (nome.Contains("diff")) colore = t;
        }
        if (colore == null || alfa == null)
        {
            EditorUtility.DisplayDialog("Unisci colore e trasparenza",
                "Seleziona due texture: una con \"diff\" e una con \"alpha\" nel nome.", "OK");
            return;
        }

        string pathColore = AssetDatabase.GetAssetPath(colore);
        string pathAlfa = AssetDatabase.GetAssetPath(alfa);
        Salvate sc = RendiLeggibile(pathColore);
        Salvate sa = RendiLeggibile(pathAlfa);
        try
        {
            colore = AssetDatabase.LoadAssetAtPath<Texture2D>(pathColore);
            alfa = AssetDatabase.LoadAssetAtPath<Texture2D>(pathAlfa);
            int w = colore.width, h = colore.height;
            Color[] pc = colore.GetPixels();
            bool stessaMisura = alfa.width == w && alfa.height == h;
            Color[] pa = stessaMisura ? alfa.GetPixels() : null;
            Color[] pr = new Color[pc.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float a = stessaMisura
                        ? pa[i].r
                        : alfa.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h).r;
                    Color c = pc[i];
                    c.a = a;
                    pr[i] = c;
                }
            }

            Texture2D risultato = new Texture2D(w, h, TextureFormat.RGBA32, false);
            risultato.SetPixels(pr);
            risultato.Apply();
            string cartella = Path.GetDirectoryName(pathColore);
            string nuovo = Path.Combine(cartella,
                Path.GetFileNameWithoutExtension(pathColore) + "_con_alfa.png").Replace('\\', '/');
            File.WriteAllBytes(nuovo, risultato.EncodeToPNG());
            Object.DestroyImmediate(risultato);

            AssetDatabase.ImportAsset(nuovo);
            TextureImporter imp = AssetImporter.GetAtPath(nuovo) as TextureImporter;
            if (imp != null)
            {
                imp.alphaIsTransparency = true;
                imp.SaveAndReimport();
            }
            Object creato = AssetDatabase.LoadAssetAtPath<Texture2D>(nuovo);
            Selection.activeObject = creato;
            EditorGUIUtility.PingObject(creato);
            Debug.Log("ErgoQuest: creata la texture " + nuovo);
        }
        finally
        {
            Ripristina(pathColore, sc);
            Ripristina(pathAlfa, sa);
        }
    }

    struct Salvate
    {
        public bool leggibile;
        public TextureImporterCompression compressione;
    }

    // Per leggere i pixel, la texture deve essere leggibile e non compressa (solo per un momento).
    static Salvate RendiLeggibile(string path)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        Salvate s = new Salvate();
        if (imp == null) return s;
        s.leggibile = imp.isReadable;
        s.compressione = imp.textureCompression;
        imp.isReadable = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return s;
    }

    static void Ripristina(string path, Salvate s)
    {
        TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        imp.isReadable = s.leggibile;
        imp.textureCompression = s.compressione;
        imp.SaveAndReimport();
    }
}
#endif
