using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
internal sealed partial class Whale {
    static class AccountScopeResolver {
        // Resolve within the same read snapshot. Never interpolate titles or user identifiers.
        public const string Join=@" JOIN threads me ON me.id=(
 SELECT t.id FROM threads t WHERE t.archived=0 AND t.thread_source IS NOT 'guardian_review'
 AND t.attached_thread_parent_id IS NULL AND t.agent_path IS NULL AND t.cwd NOT LIKE '%private%' AND t.cwd NOT LIKE '%私人%'
 AND nullif(t.creator_user_id,'') IS NOT NULL AND nullif(t.creator_account_id,'') IS NOT NULL
 ORDER BY coalesce(nullif(t.recency_at_ms,0),nullif(t.recency_at,0)*1000,t.updated_at_ms,t.updated_at*1000) DESC,t.id DESC LIMIT 1)
 AND t.creator_user_id=me.creator_user_id AND t.creator_account_id=me.creator_account_id ";
    }
}
