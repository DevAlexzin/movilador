// Actualiza únicamente metadatos públicos. El lanzador crea los enlaces por separado.
import { readFileSync, writeFileSync } from "node:fs";
const items=[];
for(let page=1;;page++){
 const endpoint = "https://api.github.com/repos/sudoNks/Lyxel/releases?per_page=100&page="+page;
 const response=await fetch(endpoint);
 if(!response.ok) throw Error("GitHub HTTP "+response.status);
 const batch=await response.json();
 for(const r of batch) if(!r.draft) items.push({tag_name:r.tag_name, name:r.name, published_at:r.published_at, prerelease:r.prerelease, assets:r.assets.map(({name,size})=>({name,size}))});
 if(batch.length<100)break;
}
if(!items.length)throw Error("Catálogo vacío");
const file=new URL("index.html",import.meta.url);
const html=readFileSync(file,"utf8");
const marker=/<script id="catalog" type="application\/json">[\s\S]*?<\/script>/;
if(!marker.test(html))throw Error("No se encontró el catálogo");
writeFileSync(file,html.replace(marker,()=>'<script id="catalog" type="application/json">'+JSON.stringify(items).replaceAll("<","\\u003c")+"</script>"));
console.log(items.length,"versiones");
