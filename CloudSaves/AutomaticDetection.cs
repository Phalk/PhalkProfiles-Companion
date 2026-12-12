using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PlayniteCloudSaves {
// The timeout freezes candidates even if the game remains open. Review is
// intentionally separate from monitoring, so it never interrupts a game.
public sealed class AutomaticDetection : IDisposable {
    readonly Detection detection;
    readonly TaskCompletionSource<bool> finish=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<List<Candidate>> Results {get;}
    public string Problems=>detection.Problems;
    public bool Ending {get;set;}
    public AutomaticDetection(Detection detection,TimeSpan limit){
        this.detection=detection;
        var timeout=Task.Delay(limit);
        Results=Task.Run(async()=>{
            try{detection.Start();await Task.WhenAny(timeout,finish.Task).ConfigureAwait(false);return detection.Finish();}
            finally{detection.Dispose();}
        });
    }
    public Task<List<Candidate>> Complete(){finish.TrySetResult(true);return Results;}
    public void Dispose(){detection.Dispose();finish.TrySetResult(true);}
}
}
