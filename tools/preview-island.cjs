// Exports the same native images to a standalone viewer and an APNG loop (Node 22+).
const fs=require('node:fs'),z=require('node:zlib'),assert=require('node:assert')
const frames=[],sequence=[],pngs=[]
for(const data of fs.readFileSync('out/island/frames.txt','utf8').trim().split(/\r?\n/)){
  if(data!=='-'){
    const b=Buffer.from(data,'base64'),blocks=[]
    assert.equal(b.readUInt32BE(16),416)
    assert.equal(b.readUInt32BE(20),224)
    for(let i=8;i<b.length;){
      const size=b.readUInt32BE(i)
      assert.equal(z.crc32(b.subarray(i+4,i+8+size)),b.readUInt32BE(i+8+size))
      if(b.toString('ascii',i+4,i+8)==='IDAT')blocks.push(b.subarray(i+8,i+8+size))
      i+=12+size
    }
    frames.push(Buffer.concat(blocks))
    pngs.push('data:image/png;base64,'+data)
  }
  assert(frames.length>0)
  sequence.push(frames.length-1)
}
assert.equal(sequence.length,28*36)
const integer=n=>{const b=Buffer.alloc(4);b.writeUInt32BE(n);return b}
function chunk(type,bytes){
 const block=Buffer.concat([Buffer.from(type),bytes])
 return Buffer.concat([integer(bytes.length),block,integer(z.crc32(block))])
}
const first=Buffer.from(pngs[0].split(',')[1],'base64')
const apng=[first.subarray(0,33),chunk('acTL',Buffer.concat([integer(frames.length),integer(0)])),chunk('IDAT',frames[sequence[75]])]
let seq=0
for(let i=0;i<sequence.length;){
 let j=i+1
 while(j<sequence.length && sequence[i]===sequence[j])j++
 const timing=Buffer.alloc(6)
 timing.writeUInt16BE(j-i);timing.writeUInt16BE(36,2)
 apng.push(chunk('fcTL',Buffer.concat([integer(seq++),integer(416),integer(224),integer(0),integer(0),timing])))
 apng.push(chunk('fdAT',Buffer.concat([integer(seq++),frames[sequence[i]]])))
 i=j
}
apng.push(chunk('IEND',Buffer.alloc(0)))
fs.writeFileSync('out/Smart-Island.png',Buffer.concat(apng))
let page=fs.readFileSync('tests/IslandPreview.html','utf8')
  .replace('@FRAMES@',JSON.stringify(pngs)).replace('@STEPS@',JSON.stringify(sequence))
  .replace('@FONT@',fs.readFileSync('assets/fonts/RobotoFlex-latin.woff2','base64'))
  .replace('@OFL@',fs.readFileSync('assets/fonts/OFL.txt','utf8').replaceAll('--','—'))
for(let i=0;i<3;i++)page=page.replaceAll('@ART'+i+'@',fs.readFileSync('out/island/art'+i+'.png','base64'))
assert(!/@(FONT|FRAMES|STEPS|ART[012])@/.test(page))
fs.writeFileSync('out/Smart-Island.html',page)
console.log(sequence.length+' images verified. Open out/Smart-Island.html')
