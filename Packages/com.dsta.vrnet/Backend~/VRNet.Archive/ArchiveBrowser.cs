namespace VRNet.Backend;

internal static class ArchiveBrowser
{
    internal const string BaseStyles="""
    :root{color-scheme:dark;font:16px system-ui;background:#0b151f;color:#eaf2f8}body{max-width:1350px;margin:0 auto;padding:40px 28px}
    header{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:20px}h1{font-size:34px;margin:5px 0}p{color:#a8bdcc;line-height:1.6}
    .tag{color:#67d5c0;letter-spacing:.16em;font-size:12px;font-weight:700}.tools{display:flex;flex-wrap:wrap;gap:12px;align-items:center}button,a{background:#193746;color:#edf7ff;border:1px solid #315366;border-radius:7px;padding:10px 14px;text-decoration:none;cursor:pointer}
    nav{display:flex;flex-wrap:wrap;gap:8px;margin:0 0 26px}nav a{color:#a8bdcc;background:#10202c;border-color:#223b4a}nav a[aria-current="page"]{color:#eaf2f8;background:#193746;border-color:#67d5c0}
    """;

    internal const string Html="""
    <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
    <title>VRNet recordings</title><style>
    """+BaseStyles+"""
    .stats{display:flex;gap:18px;margin:32px 0}.stat{flex:1;background:#122330;border:1px solid #223b4a;border-radius:10px;padding:20px}.stat strong{display:block;font-size:27px;margin-top:8px}.stat span{color:#a8bdcc;font-size:14px}
    .list{overflow:auto;background:#10202c;border:1px solid #223b4a;border-radius:10px}table{width:100%;border-collapse:collapse}td,th{text-align:left;padding:18px 16px;border-bottom:1px solid #223b4a}th{font-size:12px;letter-spacing:.07em;color:#a8bdcc}td{font-size:14px}small{display:block;color:#93acbc;margin-top:6px}.downloads{white-space:nowrap}.downloads a,.downloads button{display:inline-block;font-size:13px;margin-right:7px;padding:7px 10px}.empty{padding:56px;text-align:center;color:#a8bdcc}.notice{color:#f6bc74}footer{color:#829eaf;font-size:13px;margin-top:22px;overflow-wrap:anywhere}details{margin:22px 0}summary{cursor:pointer;color:#aad6e7}
    </style><nav aria-label="Archive navigation"><a aria-current="page" href="/">Recordings</a></nav>
    <header><div><div class="tag">TRAINING ARCHIVE</div><h1>VRNet recordings</h1><p>Completed courses from your instructor tablets, saved on this PC.</p></div><div class="tools"><span id="health">Connecting…</span><button id="refresh">Refresh</button></div></header>
    <section class="stats"><div class="stat"><span>Saved courses</span><strong id="count">—</strong></div><div class="stat"><span>Training time</span><strong id="duration">—</strong></div><div class="stat"><span>Archive storage</span><strong id="size">—</strong></div></section>
    <div id="error" class="notice"></div><div class="list"><table><thead><tr><th>COURSE / STARTED</th><th>PROJECT / TABLET</th><th>DURATION</th><th>SIZE</th><th>ACTIONS</th></tr></thead><tbody id="rows"></tbody></table><div id="empty" class="empty">No completed uploads yet. Stop a training session on a configured tablet to archive it here.</div></div>
    <details><summary>Tablet connection</summary><p id="address"></p><p>Copy the private setup file to your instructor device and choose PC archive in Recordings.</p><a href="/admin/tablet-config">Download tablet setup file</a><p>Keep the setup file private. It grants access to the archive API.</p></details>
    <footer><span id="location"></span><p>Only verified, completed uploads appear here. Tablet and PC copies are independent. Delete from PC removes only this archive and cannot trigger a new upload. Download JSON for the original replay file, or gzip for a smaller transfer.</p></footer>
    <script>
    const el=id=>document.getElementById(id),size=n=>n>=1073741824?(n/1073741824).toFixed(2)+' GiB':(n/1048576).toFixed(1)+' MiB';
    const duration=s=>{s=Math.round(s||0);return Math.floor(s/3600)+':'+String(Math.floor(s/60)%60).padStart(2,'0')+':'+String(s%60).padStart(2,'0')};
    const cell=(row,text,sub)=>{const td=document.createElement('td');td.textContent=text;if(sub){const small=document.createElement('small');small.textContent=sub;td.append(small)}row.append(td);return td};
    async function refresh(){try{const response=await fetch('/admin/recordings');if(!response.ok)throw Error('Archive is unavailable.');const data=await response.json();el('rows').replaceChildren();let seconds=0,bytes=0;
      for(const r of data.Recordings){const h=JSON.parse(r.HeaderJson),s=JSON.parse(r.SummaryJson);seconds+=s.Duration||0;bytes+=r.CompressedBytes;const row=document.createElement('tr');cell(row,(h.Title||'Exercise')+' · '+(h.Scenario||'Practice'),new Date(h.StartedUtc).toLocaleString());cell(row,h.ProjectId||'VRNet',r.TabletName);cell(row,duration(s.Duration),s.Reason);cell(row,size(r.CompressedBytes),size(r.OriginalBytes)+' original');const links=cell(row,'');links.className='downloads';for(const f of ['json','gzip']){const a=document.createElement('a');a.href='/admin/download/'+encodeURIComponent(r.RecordingId)+'?format='+f;a.textContent=f==='json'?'JSON':'gzip';links.append(a)}const remove=document.createElement('button');remove.textContent='Delete from PC';remove.onclick=()=>removeRecording(r,h,remove);links.append(remove);el('rows').append(row)}
      el('count').textContent=data.Recordings.length;el('duration').textContent=duration(seconds);el('size').textContent=size(bytes);el('empty').hidden=data.Recordings.length>0;el('address').textContent='Upload address: '+data.Address;el('location').textContent='Archive folder: '+data.Root;el('health').textContent='● Ready';el('error').textContent='';
    }catch(e){el('health').textContent='Offline';el('error').textContent=e.message}}
    async function removeRecording(r,h,button){
      const name=(h.Title||'Exercise')+' · '+new Date(h.StartedUtc).toLocaleString();
      if(!confirm('Delete this recording from this PC?\n\n'+name+'\n\nThe tablet copy stays untouched. It will not be uploaded again.'))return;
      button.disabled=true;
      try{const response=await fetch('/admin/recordings/'+encodeURIComponent(r.RecordingId),{method:'DELETE',headers:{'X-VRNet-Local-Action':'delete-recording'}});
        if(!response.ok)throw Error('Could not delete the PC recording. Close other file tools and try again.');await refresh();
      }catch(e){el('error').textContent=e.message;button.disabled=false;}
    }
    el('refresh').onclick=refresh;refresh();setInterval(refresh,10000);
    </script></html>
    """;
}
