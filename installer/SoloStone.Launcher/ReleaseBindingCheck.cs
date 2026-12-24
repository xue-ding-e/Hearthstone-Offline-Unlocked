using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoloStone
{
    // Use this release's embedded contract even when an older launcher runs check-client from staging.
    public sealed class ReleaseBindingCheck : IBindingCheck
    {
        static string[] ReadRows(string name) =>
            ClientBindings.ReadRows(typeof(ReleaseBindingCheck).Assembly.GetManifestResourceStream(name));

        public BindingResult Check(string clientFolder) {
            try {
                string managed=Safety.Child(clientFolder,"Hearthstone_Data/Managed");
                bool macClient=false;
                if(!Directory.Exists(managed)) {
                    string macManaged=Safety.Child(clientFolder,"Hearthstone.app/Contents/Resources/Data/Managed");
                    if(Directory.Exists(macManaged)) { managed=macManaged; macClient=true; }
                }
                if(!Directory.Exists(managed)) throw new InvalidDataException("Client libraries are missing.");
                var required=ReadRows("client-bindings.txt");
                // Classic feature failures disable that feature in the plugin. Every other row gates launch.
                var optional=new HashSet<string>(ReadRows("classic-bindings.txt").Select(row=>row.Substring(row.IndexOf('\t')+1)),StringComparer.Ordinal);
                using(var client=new BindingScan.Client(new[]{managed},fullClient:true)) {
                    foreach(string row in required) {
                        if(optional.Contains(row)) continue;
                        if(macClient && (row.Contains("\tUnityTouchScreenService\t") || row.Contains("\tPowerSource\t"))) continue;
                        string problem=client.Problem(row);
                        if(problem!=null) return BindingResult.Failed(problem);
                    }
                }
                return BindingResult.Passed;
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException
                || e is BadImageFormatException || e is ArgumentException || e is InvalidDataException || e is IndexOutOfRangeException || e is KeyNotFoundException) {
                return new BindingResult { State=BindingState.Unreadable, Reason="Could not verify the client binding contract. "+e.Message };
            }
        }
    }
}
