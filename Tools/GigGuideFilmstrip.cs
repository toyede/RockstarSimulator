// Unity Pipeline run_script (outside Assets; never included in a player).
// Build(topic, sourceDirectory) accepts eight Game View PNGs named 0.png ... 7.png,
// or the approved first-show screenshot sequence. Source images are never modified.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class GigGuideFilmstrip
{
    // Older Pipeline CLIs cannot transmit a JSON array through --args; set this
    // editor-session-only path and use one of the no-argument entry points.
    static string Source => SessionState.GetString("RaccoonRoll.GigGuide.SourceDirectory", "");
    public static string Cards() => Build("Cards", Source);
    public static string Fever() => Build("Fever", Source);
    public static string Requests() => Build("Requests", Source);
    const int W = 384, H = 216;
    struct Shot
    {
        public string name;
        public float x,y,width;
        public Shot(string name, float x, float y, float width)
        { this.name=name; this.x=x; this.y=y; this.width=width; }
    }
    static Shot[] Cuts(string topic)
    {
        // Top-left pixels on the 1920x1080 reference capture. Frame the gesture,
        // not the old debug HUD, timer, or instructions embedded around the edges.
        const string card="01-first-card", fan="02-crowd", meter="03-fever-meter",
            fever="04-live-fever", special="05-special-audience";
        if (topic=="Cards") return new [] {
            new Shot(card,610,650,645), new Shot(card,648,688,570), new Shot(card,655,708,552),
            new Shot(fan,590,154,740), new Shot(fan,625,178,661), new Shot(fan,650,185,620),
            new Shot(fan,674,190,590), new Shot(fan,674,190,590) };
        if (topic=="Fever") return new [] {
            new Shot(meter,1130,110,555), new Shot(meter,1180,119,490), new Shot(meter,1200,126,465),
            new Shot(fever,350,321,1220), new Shot(fever,418,333,1090), new Shot(fever,430,335,1060),
            new Shot(fever,625,681,676), new Shot(fever,625,681,676) };
        if (topic=="Requests") return new [] {
            new Shot(special,964,188,304), new Shot(special,972,196,278),
            new Shot(special,681,729,525), new Shot(special,710,749,460),
            new Shot(special,724,558,595), new Shot(special,763,358,605),
            new Shot(special,965,192,303), new Shot(special,970,195,294) };
        throw new ArgumentException("Expected Cards, Fever or Requests");
    }

    public static string Build(string topic, string sourceDirectory)
    {
        var shots = Cuts(topic);
        bool sequence = File.Exists(Path.Combine(sourceDirectory,"0.png"));
        var sheet = new Texture2D(W*4,H*2,TextureFormat.RGBA32,false);
        var capture = new Texture2D(2,2,TextureFormat.RGBA32,false);
        string prev = null;
        Color32[] pixels = null;
        try {
            for (int i=0;i<8;i++) {
                Shot s=shots[i];
                string name=sequence ? i.ToString() : s.name;
                if (prev != name) {
                    if (!capture.LoadImage(File.ReadAllBytes(Path.Combine(sourceDirectory,name+".png"))))
                        throw new IOException("Unreadable capture: "+name);
                    pixels=capture.GetPixels32(); prev=name;
                }
                var outPixels=new Color32[W*H];
                int cw=capture.width, ch=capture.height;
                float x=sequence?0:s.x/1920f*cw, y=sequence?0:s.y/1080f*ch;
                float w=sequence?cw:s.width/1920f*cw, h=sequence?ch:s.width/1920f*ch;
                for (int row=0;row<H;row++)
                    for (int col=0;col<W;col++) {
                        int sx=Mathf.Clamp((int)(x+(col+.5f)*w/W),0,cw-1);
                        int sy=Mathf.Clamp(ch-1-(int)(y+(H-row-.5f)*h/H),0,ch-1);
                        outPixels[row*W+col]=pixels[sy*cw+sx];
                    }
                sheet.SetPixels32(i%4*W,i<4?H:0,W,H,outPixels);
            }
            sheet.Apply(false);
            string path="Assets/Resources/TutorialGuide/Gig"+topic+".png";
            var encoded=sheet.EncodeToPNG();
            File.WriteAllBytes(path,encoded);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var imp=(TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType=TextureImporterType.Default;
            imp.npotScale=TextureImporterNPOTScale.None; imp.mipmapEnabled=false;
            imp.isReadable=false; imp.filterMode=FilterMode.Point; imp.wrapMode=TextureWrapMode.Clamp;
            imp.alphaSource=TextureImporterAlphaSource.None; imp.maxTextureSize=2048;
            imp.textureCompression=TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            var imported=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!imported || imported.width!=W*4 || imported.height!=H*2) throw new InvalidDataException(path);
            return topic+" | 8 frames | "+imported.width+"x"+imported.height+" | "+encoded.Length+" bytes";
        } finally {
            UnityEngine.Object.DestroyImmediate(capture);
            UnityEngine.Object.DestroyImmediate(sheet);
        }
    }
}
