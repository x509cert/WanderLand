// Merge the supplied Three.js models by articulated joint, in bind-pose space.
const output=[];
const guide=stars.map(({name,heading,alt,points,edges})=>({
    Name:name,Heading:heading,Altitude:alt,Edges:edges,
    Stars:points.map(([x,y,magnitude,name,type,distance,light])=>({
        X:x,Y:y,Magnitude:magnitude,Name:name,Type:type,Distance:distance,Light:light,Fact:starFacts[name]??null
    }))
}));
const charts=JSON.stringify({
    Credit:'Tangent-plane charts adapted from David Nash / Astronexus, HYG 4.1 (https://www.astronexus.com/hyg). CC BY-SA 4.0 https://creativecommons.org/licenses/by-sa/4.0/',
    Charts:guide
});
output.push('BAKED:Stars.json:'+btoa(String.fromCharCode(...new TextEncoder().encode(charts))));
function image(name,canvas) {
    output.push(`BAKED:${name}.png:${canvas.toDataURL().split(',')[1]}`);
}
if(atlas.image.getContext('2d').getImageData(512,1536,1,1).data[3]!==255)throw Error('Missing bark');
image('Forest',atlas.image);
faces.forEach((t,i)=>image('Face'+i,t.image));

function bake(name,parts,pivot=new THREE.Vector3()) {
    const vertices=[],indices=[],seen=new Map(),rgb=new THREE.Color();
    for(const {g,color,tag=0} of parts) {
        const a=g.attributes;
        for(let k=0;k<(g.index?.count??a.position.count);k++) {
            const i=g.index?g.index.getX(k):k;
            if(a.color)rgb.fromBufferAttribute(a.color,i);else rgb.copy(color);
            const data=[a.position.getX(i),a.position.getY(i),a.position.getZ(i),
                ...[a.normal.getX(i),a.normal.getY(i),a.normal.getZ(i)].map(v=>Math.round(v*127)),
                Math.round((a.uv?.getX(i)??.875)*65535),Math.round((1-(a.uv?.getY(i)??.125))*65535),
                rgb.getHex(),tag];
            const key=data.join(',');
            if(!seen.has(key)) {
                seen.set(key,vertices.length);
                vertices.push(data);
            }
            indices.push(seen.get(key));
        }
    }
    if(vertices.length>65535)throw Error(name+' too large '+vertices.length);
    const bytes=new Uint8Array(20+vertices.length*23+indices.length*2);
    const view=new DataView(bytes.buffer);
    new Float32Array(bytes.buffer,0,3).set(pivot.toArray());
    view.setUint32(12,vertices.length,true);
    view.setUint32(16,indices.length,true);
    let offset=20;
    for(const v of vertices) {
        for(let i=0;i<3;i++){view.setFloat32(offset,v[i],true);offset+=4}
        for(let i=3;i<6;i++)bytes[offset++]=v[i];
        for(let i=6;i<8;i++){view.setUint16(offset,v[i],true);offset+=2}
        for(const shift of [16,8,0])bytes[offset++]=v[8]>>shift;
        bytes[offset++]=v[9];
    }
    for(const i of indices){view.setUint16(offset,i,true);offset+=2}
    let binary='';
    for(let i=0;i<bytes.length;i+=8192)binary+=String.fromCharCode(...bytes.subarray(i,i+8192));
    output.push(`BAKED:${name}:${btoa(binary)}`);
}
for(const [key,templates] of Object.entries(TP)) {
    const list=Array.isArray(templates)?templates:[templates];
    list.slice(0,2).forEach((part,i)=>{
        bake(key+i,[{g:propGeometry(part)}]);
    });
}
// Keep the stone ring and each log with its end cap separate for the camp sequence.
bake('hearth',[{g:propGeometry(T(fireParts.slice(0,10)))}]);
for(let i=0;i<5;i++)
    bake('kindling'+i,[{g:propGeometry(T(fireParts.slice(10+i*2,12+i*2)))}]);
bake('canteen',[{g:propGeometry(T([
    P(Cyl(.064,.064,.21,20),'#307c91'),
    P(Cyl(.036,.064,.04,20),'#b7c4bd',{m:M(0,.125,0)}),
    P(Cyl(.035,.035,.045,20),'#263e4b',{m:M(0,.165,0)}),
    P(Cyl(.066,.066,.02,20),'#263e4b',{m:M(0,-.1,0)})
]))}]);
// Individual tapered blades avoid conspicuous straight edges on slopes.
const blades=[],randomBlade=mulberry32(9401);
for(let i=0;i<160;i++){
    const x=randomBlade()*2-1,z=randomBlade()*2-1;
    const h=.09+randomBlade()*.32,lean=randomBlade()*.17;
    const g=new THREE.BufferGeometry();
    g.setAttribute('position',new THREE.Float32BufferAttribute([
        -.014,-.09,0,.014,-.09,0,-.011,h*.56,lean*.25,.011,h*.56,lean*.25,0,h,lean
    ],3));
    g.setIndex([0,1,2,2,1,3,2,3,4]);
    blades.push(P(g,'#465522',{m:M(x,0,z,0,randomBlade()*6.28),nf:()=>[0,1,0],
        c2:randomBlade()<.65?'#91a749':'#b9b864',h}));
}
bake('grass0',[{g:propGeometry(T(blades))}]);
function rig(name,root,bones={},local=false) {
    root.updateWorldMatrix(true,true);
    const fromWorld=local?root.matrixWorld.clone().invert():new THREE.Matrix4();
    const groups=new Map();
    root.traverseVisible(m=>{
        if(!m.isMesh)return;
        let bone=m;
        while(bone!==root&&!Object.values(bones).includes(bone))bone=bone.parent;
        const g=m.geometry.clone();
        if(g.morphAttributes.position?.length) {
            const grip=name==='grip'?1:.36;
            for(const attribute of ['position','normal']){
                const base=g.attributes[attribute].array,curl=g.morphAttributes[attribute][0].array;
                for(let j=0;j<base.length;j++)base[j]=lerp(base[j],curl[j],grip);
            }
        }
        g.applyMatrix4(fromWorld.clone().multiply(m.matrixWorld));
        if(m!==faceMesh)g.deleteAttribute('uv');
        const tag=m===bones.eyes?9:m.material===hideMat?8:name==='trout'?11:
            ['hawk','owl','woodpecker'].includes(name)?10:
            m===faceMesh?1:m.material===mat(SKIN)?2:m.material===mat(JACKET)?3:m.material===mat(HAT)?4:
            m===lens?5:m.material===mat(HAIR)?6:m.material===mat(BOOT)?7:0;
        if(!groups.has(bone))groups.set(bone,[]);
        groups.get(bone).push({g,color:m.material.color,tag});
    });
    for(const [bone,parts] of groups) {
        const suffix=Object.keys(bones).find(k=>bones[k]===bone);
        bake(suffix?name+'.'+suffix:name,parts,bone.getWorldPosition(new THREE.Vector3()).applyMatrix4(fromWorld));
    }
}
// The hand and barrel share wrist space. The lens pivot is the light emitter.
rig('grip',torchHand.wrist,{lens},true);
flashlight.visible=false;
const bones={torso,head,pack,roll,tail};
for(const [i,leg] of legs.entries()){
    for(const key of ['hip','knee','foot','shoulder','elbow','wrist'])bones[key+i]=leg[key];
    for(let row=0;row<4;row++) {
        const y=.041-row*.016,z=.072+row*.024;
        for(const sign of [-1,1]) {
            const x=sign*.045;
            piping(leg.foot,'#ad9570',[[x,y,z],[0,y+.006,z+.013],[-x,y-.012,z+.023]],.0027);
            part(new THREE.TorusGeometry(.006,.0018,5,12),'#857562',x,y,z,leg.foot,1,1,1,-.63);
        }
    }
    for(let j=0;j<8;j++)part(Box(.115,.009,.017),'#191814',0,-.086,-.047+j*.033,leg.foot);
    piping(leg.hip,'#31352e',[[leg.side*.095,-.066,0],[leg.side*.084,-.24,.008],
        [leg.side*.076,-.36,.005],[leg.side*.072,-.42,.01]],.002);
}
// Individual teeth follow the front panel rather than floating above the body.
for(const zip of zippers) {
    const path=zip.geometry.parameters.path;
    for(let j=0;j<42;j++){
        const p=path.getPointAt(j/42);
        part(Box(.007,.003,.003),'#8c8270',(j%2?1:-1)*.003,p.y,p.z+.006,zip);
    }
}
for(let i=0;i<2;i++){
    setAppearance(i===1,false);
    for(const h of Object.values(hats))h.visible=false;
    rig('hiker'+i,hero,bones);
}
setAppearance(false,false);
hero.updateMatrixWorld(true);
for(const [key,h] of Object.entries(hats)){h.visible=true;rig(key,h)}
shades.visible=true;rig('shades',shades);
rig('owl',owl.body,{head:owl.skull,eyes:owl.gaze});
rig('woodpecker',pecker);
bake('perch',[{g:propGeometry(T(branch))}]);
for(const kind of ['deer','fox','rabbit','goat','kid','babyGoat']) {
    const root=mammal(kind);
    const [neck,tail]=root.children[0].children;
    const [ear0,ear1,eyes]=neck.children;
    eyes.geometry.computeBoundingBox();
    eyes.geometry.boundingBox.getCenter(eyes.position);
    eyes.geometry.center();
    const joints={neck,tail,ear0,ear1,eyes};
    root.children.slice(1).forEach((leg,i)=>{
        const shin=leg.children[0];
        joints['leg'+i]=leg;
        joints['shin'+i]=shin;
        joints['paw'+i]=shin.children[0];
    });
    // Round the muzzle and paws of the small mammals, which share the ungulate base rig.
    if(kind==='fox'||kind==='rabbit'){
        const fox=kind==='fox',size=fox?.105:.083,h=fox?.148:.1;
        const face=neck.geometry.attributes.position,colors=neck.geometry.attributes.color;
        const tip=h*.56+size*(fox?2.33:1.54),pale=C(fox?'#fae5bf':'#c8b497');
        for(let i=0;i<face.count;i++){
            const x=face.getX(i),y=face.getY(i)-h,z=face.getZ(i);
            const u=sm(h*.56+size*.72,tip,z);
            if(!fox)face.setZ(i,z-.039*u);
            const bib=sm(-.02,.035,-y-.28*(z-h*.56)+Math.abs(x)*.51)*sm(.01,.09,z);
            new THREE.Color().fromBufferAttribute(colors,i).lerp(pale,bib*.8).toArray(colors.array,3*i);
        }
        if(fox){
            tail.geometry.scale(1.38,1.28,1).translate(0,-.023,0);
            const tufts=[],rng=mulberry32(8231);
            for(let i=0;i<240;i++){
                const a=rng()*Math.PI*2,t=.07+rng()*.81;
                const r=.038+.063*Math.sin(Math.PI*t);
                const x=Math.sin(a)*r,y=Math.cos(a)*r;
                const cy=-.014-.041*t,sz=.64*t;
                const color=t>.69?'#e6dbc3':i%2?'#ae5029':'#904322';
                bough(tufts,[[.76*x,cy+.8*y,-sz,.012],
                    [.94*x,cy+y,-sz-.032,.009],
                    [1.05*x,cy+1.09*y,-sz-.06-rng()*.036,.0003]],5,15,color);
            }
            tail.add(animalMesh(tufts,hideMat));
            for(const ear of [ear0,ear1])ear.geometry.scale(1.24,1.15,1);
        }else{
            eyes.geometry.scale(1.02,1.38,1.27);
            tail.geometry.scale(1,.84,.77);
            for(const leg of [joints.leg0,joints.leg1])leg.geometry.scale(1.22,1,1.31);
        }
        const z=fox?tip-.039:tip-.065,whiskers=[];
        for(const side of [-1,1]){
            whiskers.push(oval(fox?'#f3ddb4':'#bcaa91',side*.018,h-.043,z,.024,.022,.028));
            whiskers.push(oval('#171312',side*.013,h-.041,fox?tip+.008:tip-.032,.005,.004,.004));
        }
        whiskers.push(oval(fox?'#1d1715':'#775449',0,h-.036,fox?tip:tip-.039,.024,.015,.014));
        for(const side of [-1,1])for(let i=0;i<6;i++)
            bough(whiskers,[[side*.034,h-.053+i*.004,z,.0008],
                [side*.081,h-.047+i*.008,z+.015,.00055],
                [side*(.137+i*.006),h-.066+i*.015,z+.029-i*.018,.00015]],4,15,'#ddc59f');
        neck.add(animalMesh(whiskers));
        for(let i=0;i<4;i++){
            const paw=joints['paw'+i],sock=fox?'#38241e':'#d4c2a3',r=fox?.018:.013;
            const toes=[oval(sock,0,-r*.52,0,r*1.9,r*1.48,r*2.4)];
            for(let j=-1;j<=1;j++)toes.push(oval(sock,j*r*1.04,-r*1.08,r*(2.28-.31*Math.abs(j)),r*.71,r*.86,r*1.32));
            paw.geometry.dispose();
            paw.geometry=animalMesh(toes).geometry;
        }
    }
    if(kind==='deer')for(const ear of [ear0,ear1])ear.geometry.scale(1.38,1.1,1);
    rig(kind,root,joints);
}
for(const kind of ['collie','labrador','husky','shepherd','bernese',...Object.keys(catCoats)]) {
    const root=new THREE.Group();
    const pet=kind in catCoats?buildCat(root,kind):buildDog(root,kind);
    root.scale.setScalar(pet.scale);
    const joints={neck:pet.neck,head:pet.skull,eyes:pet.gaze,ear0:pet.ears[0],ear1:pet.ears[1],tail:pet.tail};
    if(pet.mouth)Object.assign(joints,{mouth:pet.mouth,tongue:pet.tongue});
    pet.legs.forEach((leg,i)=>{
        joints['leg'+i]=leg.thigh;
        for(const key of ['shin','ankle','paw'])joints[key+i]=leg[key];
    });
    rig(kind,root,joints);
}
hawk.visible=true;
const [rudder,wing0,wing1]=hawk.children[0].children;
rig('hawk',hawk,{rudder,wing0,wing1,tip0:wing0.children[0],tip1:wing1.children[0]});
const fish=trout(),[fin,flipper0,flipper1]=fish.children[0].children;
rig('trout',fish,{fin,flipper0,flipper1});
rig('boat',boat);
paddle.visible=true;rig('paddle',paddle);
document.body.textContent=output.join('\n');
