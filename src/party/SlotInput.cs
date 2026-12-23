using System;
using System.Linq;
using InControl;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace Threadbound {
    public sealed partial class RoomMenu {
        bool slotReady,slotAccept,slotCancel;
        int slotDirection;
        float slotRepeat;
        // SSMP calls HideCurrentMenu after hiding the lobby. Its MAIN_MENU
        // branch sets isFadingMenu then exits without clearing it. This hook
        // runs only after the native GoToProfileMenu coroutine has completed.
        static void ProfileShown(){
            if(current==null || current.room==null || Readout.Room!="Menu_Title")return;
            var menu=UIManager.instance;
            if(menu==null || menu.menuState!=GlobalEnums.MainMenuState.SAVE_PROFILES ||
               !InputHandler.Instance.acceptingInput)return;
            current.slotReady=false;
            if(menu.IsFadingMenu)AccessTools.Field(typeof(UIManager),"isFadingMenu").SetValue(menu,false);
        }
        // One consumer per button press. Silksong retains ownership of the slot,
        // the save validation, confirmation prompts, keyboard and mouse.
        static bool ProfileInput(){
            if(current==null || current.room==null)return true;
            try{return !current.ReadSlots(InputManager.ActiveDevice,Time.realtimeSinceStartup);}
            catch(Exception e){
                Debug.LogWarning("Threadbound profile input: "+e.Message);
                return true;
            }
        }
        bool ReadSlots(InputDevice device,float now){
            var menu=UIManager.instance;
            var events=EventSystem.current;
            if(device==null || (page!=Page.Slots && page!=Page.Playing && page!=Page.Connecting) ||
               menu==null || events==null || menu.menuState!=GlobalEnums.MainMenuState.SAVE_PROFILES ||
               Readout.Room!="Menu_Title" || menu.IsFadingMenu ||
               !events.sendNavigationEvents || !InputHandler.Instance.acceptingInput){
                slotReady=false;return false;
            }
            bool accept=device.Action1.IsPressed,cancel=device.Action2.IsPressed;
            float y=device.LeftStickY.Value;
            int d=device.DPadUp.IsPressed?-1:device.DPadDown.IsPressed?1:
                Math.Abs(y)<.55f || Math.Abs(device.LeftStickX.Value)>Math.Abs(y)?0:y>0?-1:1;
            bool go=accept&&!slotAccept,back=cancel&&!slotCancel;
            slotAccept=accept;slotCancel=cancel;
            bool changed=slotDirection!=d;slotDirection=d;
            if(!slotReady){
                slotReady=!accept && !cancel && d==0;
                return !slotReady;
            }
            if(!accept && !cancel && d==0)return false;
            var focus=events.currentSelectedGameObject;
            var slot=focus==null?null:focus.GetComponent<SaveSlotButton>();
            // Never map confirm onto a delete/restore prompt or an unrelated widget.
            if(focus!=null && focus.activeInHierarchy && slot==null)return false;
            if(back){Call("OnSaveMenuBackPressed");slotReady=false;return true;}
            if(slot!=null && !slot.IsInteractable())return false;
            if(slot==null || (d!=0 && (changed || now>=slotRepeat))){
                var slots=UnityEngine.Object.FindObjectsByType<SaveSlotButton>(FindObjectsSortMode.None)
                    .Where(x=>x.isActiveAndEnabled && x.IsInteractable()).OrderBy(x=>x.SaveSlotIndex).ToArray();
                if(slots.Length==0)return false;
                int index=slot==null?0:(Array.IndexOf(slots,slot)+d+slots.Length)%slots.Length;
                events.SetSelectedGameObject(slots[index].gameObject);
                slotRepeat=now+(changed?.36f:.14f);
            }else if(go && d==0 && !cancel){
                slotReady=false;
                ExecuteEvents.Execute(focus,new BaseEventData(events),ExecuteEvents.submitHandler);
            }
            return true;
        }
    }
}
