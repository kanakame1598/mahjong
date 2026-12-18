const V='mj-v2',A=['./','index.html','manifest.webmanifest','xlsx.full.min.js','icon-180.png','icon-192.png','icon-512.png','wind0.png','wind1.png','wind2.png','wind3.png'];
self.addEventListener('install',e=>{e.waitUntil(caches.open(V).then(c=>c.addAll(A)));self.skipWaiting()});
self.addEventListener('activate',e=>e.waitUntil(caches.keys().then(k=>Promise.all(k.filter(x=>x!=V).map(x=>caches.delete(x))))));
self.addEventListener('fetch',e=>{if(e.request.method!='GET')return;e.respondWith(caches.match(e.request).then(c=>{const f=fetch(e.request).then(r=>{if(r.ok)caches.open(V).then(x=>x.put(e.request,r.clone()));return r}).catch(()=>c);return c||f}))});
