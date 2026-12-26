using System;
using System.Threading.Tasks;

// Each source has a single owner on the dispatcher. A failed source backs off
// independently and never keeps its busy flag or publishes after shutdown.
internal sealed partial class Whale {
    sealed class RefreshJob {
        readonly string scope;
        double retryAt;
        public bool Running{get;private set;}
        public RefreshJob(string name){scope=name;}
        public async void Start<T>(Whale owner,Func<Task<T>> read,Action<T> apply){
            if(Running||owner.closed||owner.ending||owner.Now<retryAt)return;
            Running=true;
            try{
                T value=await read();
                if(owner.closed||owner.ending||owner.Dispatcher.HasShutdownStarted)return;
                apply(value);
                owner.health.Ok(scope);retryAt=0;
            }catch(Exception e){
                retryAt=owner.Now+2500;
                if(!owner.closed)owner.Fault(scope,e);
            }finally{Running=false;}
        }
    }
}
