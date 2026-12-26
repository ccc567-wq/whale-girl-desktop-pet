using System;
using System.Collections.Generic;

internal sealed partial class Whale {
    // Diagnostic summaries live in memory only. Do not retain paths, input, or API responses.
    sealed class RuntimeHealth{
        readonly Dictionary<string,string> issues=new Dictionary<string,string>();
        public int Count{get{return issues.Count;}}
        public void Fail(string scope,Exception e){
            issues[scope]=e==null?"暂时不可用":e.GetType().Name;
        }
        public void Ok(string scope){issues.Remove(scope);}
        public IEnumerable<string> Issues{get{return issues.Keys;}}
    }
    readonly RuntimeHealth health=new RuntimeHealth();
    void Fault(string scope,Exception e){health.Fail(scope,e);}
}
