using System;
using System.Collections.Generic;
using System.Windows.Controls;

internal sealed partial class Whale {
    // Each visit keeps the actual route and viewport. Changing a preference redraws
    // the current page without losing the user's scroll position or inserting a visit.
    sealed class HubVisit {
        public readonly string Page;
        public readonly double Offset;
        public HubVisit(string page,double offset){Page=page;Offset=offset;}
    }
    readonly Stack<HubVisit> visits=new Stack<HubVisit>();
    ScrollViewer hubScroll;
    double CurrentOffset{get{return hubScroll==null?0:hubScroll.VerticalOffset;}}
    void ShowHub(string page){
        if(!CanOpenHub)return;
        visits.Clear();
        if(page!="home"&&page!="menu")visits.Push(new HubVisit("home",0));
        RenderHub(page,0);
    }
    void GoToPage(string key){
        if(!CanOpenHub)return;
        if(!HubOpen||sheet==""){ShowHub(key);return;}
        if(sheet!=key)visits.Push(new HubVisit(sheet,CurrentOffset));
        RenderHub(key,0);
    }
    void BackPage(){
        if(!CanOpenHub)return;
        if(visits.Count==0){HideHub();return;}
        var last=visits.Pop();
        RenderHub(last.Page,last.Offset);
    }
    bool CanOpenHub{get{return !closed&&!ending&&active&&!Silent&&!dragging&&!rightHeld;}}
    void RedrawHub(){
        if(HubOpen&&sheet!=""&&CanOpenHub)RenderHub(sheet,CurrentOffset);
    }
}
