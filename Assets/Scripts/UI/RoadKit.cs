using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using Image = UnityEngine.UI.Image;
using Button = UnityEngine.UI.Button;

namespace ContextStage
{
    // All sizes in Canvas units. A slice scale of 3 means one ink pixel occupies 3 units.
    internal static class RoadKit
    {
        static readonly Dictionary<string, Sprite> Cache = new();
        internal static readonly Color Cream = new Color32(255,240,210,255);
        internal static readonly Color Gold = new Color32(255,207,85,255);
        public static Sprite Art(string id)
        {
            if(!Cache.TryGetValue(id, out var sprite) || !sprite)
                Cache[id] = sprite = Resources.Load<Sprite>("UI/RoadKit/"+id);
            return sprite;
        }

        public static Image Skin(Component c,string id,float scale=3)
        {
            if(!c || !c.TryGetComponent<Image>(out var img)) return null;
            var sprite = Art(id);
            if(!sprite) return img;
            img.overrideSprite=null;
            img.sprite=sprite;
            img.preserveAspect=false;
            img.type=sprite.border==Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            img.pixelsPerUnitMultiplier=1f/scale;
            img.color=Color.white;
            return img;
        }

        public static Image Add(Transform parent,string id,float w,float h,float x=0,float y=0,float scale=3)
        {
            var img=new GameObject(id,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent,false);
            Place(img,x,y,w,h);
            img.raycastTarget=false;
            return Skin(img,id,scale);
        }

        public static void Place(Component c,float x,float y,float w,float h)
        {
            if(!c)return;
            var r=(RectTransform)c.transform;
            r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;
            r.sizeDelta=new Vector2(w,h);
            r.anchoredPosition=new Vector2(x,y);
        }

        public static Image Behind(Transform parent,string id,float dx=0,float dy=0,float scale=3)
        {
            var i=Add(parent,id,dx,dy,0,0,scale);
            i.rectTransform.anchorMin=Vector2.zero;
            i.rectTransform.anchorMax=Vector2.one;
            i.transform.SetAsFirstSibling();
            return i;
        }

        public static void Key(Selectable b,string id="C03",float scale=3)
        {
            if(!b)return;
            var img=Skin(b,id,scale);
            if(!img)return;
            b.targetGraphic=img;
            b.transition=Selectable.Transition.SpriteSwap;
            var hi=Art(id+"h");
            b.spriteState=new SpriteState{highlightedSprite=hi,selectedSprite=hi,pressedSprite=Art(id+"p")};
            if(!b.TryGetComponent<RoadFocus>(out _)) b.gameObject.AddComponent<RoadFocus>();
        }

        public static void Menu(Button b,string glyph)
        {
            Key(b,"M01",2.5f);
            var width=((RectTransform)b.transform).sizeDelta.x;
            Add(b.transform,glyph,32,32,-width/2+34,1);
            var t=b.GetComponentInChildren<Text>();
            if(!t)return;
            Place(t,16,2,width-66,46);
            t.color=Cream;
            t.resizeTextForBestFit=true;t.resizeTextMinSize=16;t.resizeTextMaxSize=24;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded-=SetupMenus;
            SceneManager.sceneLoaded+=SetupMenus;
        }

        static void SetupMenus(Scene s,LoadSceneMode mode)
        {
            foreach(var root in s.GetRootGameObjects())
            {
                foreach(var image in root.GetComponentsInChildren<Image>(true))
                {
                    if(image.name=="Panel" && image.transform.parent &&
                       (image.transform.parent.name=="CreditPopup"||image.transform.parent.name=="TitleLeaderboardPopup"))
                    {
                        Skin(image,"O10",4);
                        image.transform.localScale=Vector3.one;
                    }
                    if(image.TryGetComponent<InputField>(out var field) && image.GetComponentInParent<ScoreEntryPopup>(true))
                    {
                        Skin(field,"O12");
                        if(field.textComponent)field.textComponent.color=Cream;
                    }
                }
            }
        }
    }

    internal sealed class RoadFocus : MonoBehaviour,ISelectHandler,IDeselectHandler
    {
        RectTransform marks;
        public void OnSelect(BaseEventData e)
        {
            if(e is PointerEventData)return;
            if(!marks)
            {
                marks=new GameObject("Focus",typeof(RectTransform)).GetComponent<RectTransform>();
                marks.SetParent(transform,false);marks.anchorMin=Vector2.zero;marks.anchorMax=Vector2.one;
                marks.sizeDelta=Vector2.one*8;
                for(int i=0;i<4;i++)
                {
                    var icon=RoadKit.Add(marks,"C04",18,18).rectTransform;
                    icon.anchorMin=icon.anchorMax=new Vector2(i%2,i/2);
                    icon.localScale=new Vector3(i%2==0?1:-1,i/2==0?-1:1,1);
                    icon.anchoredPosition=new Vector2(i%2==0?9:-9,i/2==0?9:-9);
                }
            }
            marks.gameObject.SetActive(true);
        }
        void OnDisable(){if(marks)marks.gameObject.SetActive(false);}
        public void OnDeselect(BaseEventData e)=>OnDisable();
    }
}
