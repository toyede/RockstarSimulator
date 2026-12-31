using UnityEngine;
using UnityEngine.EventSystems;

namespace ContextStage
{
    // The axis and the spotlight are two inputs for one printed panel.
    internal sealed class RigFocus : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        public RectTransform panel;
        public GameObject rim;
        public RigFocus other;
        bool over,held,selected;
        bool Lit => over||selected;

        public void OnPointerEnter(PointerEventData e)=>over=true;
        public void OnPointerExit(PointerEventData e)=>over=held=false;
        public void OnPointerDown(PointerEventData e)=>held=true;
        public void OnPointerUp(PointerEventData e)=>held=false;
        public void OnSelect(BaseEventData e)=>selected=!(e is PointerEventData);
        public void OnDeselect(BaseEventData e)=>selected=false;
        void OnDisable(){over=held=selected=false;}
        void Update()
        {
            if(!panel)return;
            bool lit=Lit||(other&&other.Lit);
            if(rim && rim.activeSelf!=lit)rim.SetActive(lit);
            float target=(held || (other && other.held)) ? 1f : lit ? 1.045f : 1f;
            panel.localScale=Vector3.MoveTowards(panel.localScale,Vector3.one*target,1.1f*Time.unscaledDeltaTime);
        }
    }
}
