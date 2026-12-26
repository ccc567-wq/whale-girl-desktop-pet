using System.Windows;

internal sealed partial class Whale {
    bool prayerInput;
    Anchor prayerHome;
    void SoloPrayer(bool on){
        if(on==prayerInput)return;
        prayerInput=on;
        if(on){
            positionEpoch++;
            StopSurf();HideHub();DisarmRight();
            if(localMode&&localFace!=null)localFace.Visibility=Visibility.Hidden;
            else prayerHome=anchor;
        }else{
            var home=prayerHome;
            prayerHome=null;
            if(localFace!=null)localFace.Visibility=Visibility.Visible;
            if(home!=null&&active&&!localMode&&!closed&&!ending)Place(home.x,home.y);
        }
    }
}
