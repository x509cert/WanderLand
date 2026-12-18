#version 330
in vec3 world;
in vec3 normal;
in vec3 local;
in vec2 uv;
in vec4 tint;
out vec4 finalColor;
uniform sampler2D texture0;
uniform sampler2D texture1;
uniform sampler2D texture2;
uniform vec3 eye, sun, moon, keyLight, walker, lens, torch, fire, coat;
uniform vec4 swimmer, dog;
uniform vec2 resolution;
uniform float clock, snow, clouds, flash, mist, skin, fireHeat;
uniform int surface, season, reflection, shadowPass;
uniform float portrait;

float lightDepth(vec3 p) {
    return .5 - dot(p - walker, keyLight) / 240.;
}
float visibility(vec3 n) {
    vec3 right = normalize(cross(vec3(0.,1.,0.),keyLight));
    vec3 up = cross(keyLight,right);
    vec3 offset = world-walker;
    vec2 st = vec2(dot(offset,right),dot(offset,up))/68.;
    float fade = smoothstep(.39,.49,max(abs(st.x),abs(st.y)));
    if (fade >= 1.) return 1.;
    float depth = lightDepth(world+n*.025)-.00013;
    float lit = 0.;
    for (int i=-1;i<=1;i++) for (int j=-1;j<=1;j++) {
        vec2 packedDepth = texture(texture2,st+.5+vec2(i,j)/2048.).rg;
        lit += step(depth,packedDepth.x+packedDepth.y/255.);
    }
    return mix(lit/9.,1.,fade);
}

float hash(vec2 p) {
    vec3 p3 = fract(p.xyx * .1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f*f*(3.-2.*f);
    return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),
               mix(hash(i+vec2(0,1)),hash(i+1.),f.x),f.y);
}
float fbm(vec2 p) {
    return .53*noise(p) + .27*noise(p*2.07) + .14*noise(p*4.21) + .06*noise(p*8.3);
}
float turbulence(vec3 p) {
    vec2 q = p.xz + floor(p.y)*vec2(37.,17.);
    float t = fract(p.y);
    return mix(noise(q),noise(q+vec2(37.,17.)),t*t*(3.-2.*t));
}
float flicker() {
    return .94 + .09*sin(clock*8.2) + .06*sin(clock*15.3) + .04*sin(clock*23.7);
}
vec4 flame(vec3 p) {
    float heat = sqrt(fireHeat);
    float h = (p.y+.44)/(.21+1.05*heat*flicker());
    if (h < 0. || h > 1. || dot(p.xz,p.xz) > .32) discard;

    // Advect the noise upward, bending and breaking up the plume as it cools.
    float t = clock*1.65;
    p.xz -= h*vec2(.09+.07*sin(t*2.1-h*5.),.055*sin(t*3.-h*6.));
    vec3 q = p*vec3(8.,2.4,8.) - vec3(0.,t*2.4,0.);
    vec2 curl = vec2(turbulence(q*.68),turbulence(q*.68+13.))-.5;
    p.xz += curl*(.12+.41*h);
    q.xz += 1.85*curl;
    float eddy = .57*turbulence(q)+.28*turbulence(q*2.13+t*.37)+.15*turbulence(q*4.47-t*.43);
    float radius = length(p.xz)/(.24+.17*heat);
    float fuel = .73 - radius*.84 - h*.84 + (eddy-.5)*1.64;
    float fade = smoothstep(0.,.07,h)*(1.-smoothstep(.78,1.,h))*heat;
    float body = smoothstep(-.045,.14,fuel);
    float core = smoothstep(.12,.57,fuel);
    // Thin reaction fronts stay luminous as they separate from the main flame.
    float sheet = smoothstep(-.035,.085,fuel)*(1.-smoothstep(.085,.22,fuel));
    vec3 emission = mix(vec3(1.,.26,.014),vec3(1.,.81,.31),core);
    float glow = .43*max(0.,1.-radius*.74-h*.71);
    // uv.x is the distance between slices, in metres.
    return vec4(emission,uv.x*fade*(body*(3.6+2.8*core)+sheet*2.65+glow));
}
vec3 sky(vec3 d, vec3 horizon, float day, float dusk) {
    float h = max(0., d.y), s = max(0., dot(d,sun));
    vec3 zenith = mix(vec3(.017,.032,.092),vec3(.13,.40,.74),day);
    vec3 col = mix(horizon,zenith,pow(h,.48));
    col += vec3(1,.47,.20)*dusk*pow(s,9.)*.65;
    col += vec3(1,.86,.61)*(pow(s,230.)*.55 + smoothstep(.99973,.99986,s));
    vec2 p = d.xz / (.09+h);
    if (day < 1. && h > .03) {
        float band = dot(d,normalize(vec3(.67,.4,-.58)));
        float dust = fbm(p*5.);
        float galaxy = exp(-46.*band*band)*smoothstep(.2,.85,dust);
        vec2 star = p*170.;
        float seed = hash(floor(star));
        float halo = length(fract(star)-.5);
        float sparkle = .86+.14*sin(clock*2.4+seed*2371.);
        float points = step(.992-.028*galaxy,seed)*(1.-smoothstep(.0,.32,halo))*sparkle;
        col += (1.-day)*smoothstep(.03,.28,h)*(vec3(.095,.11,.19)*galaxy +
            mix(vec3(.58,.75,1.),vec3(1.,.86,.71),hash(floor(star)+72.))*points);
    }
    float alignment = max(0.,dot(d,moon));
    float moonrise = smoothstep(-.035,.07,moon.y);
    vec3 right = normalize(cross(vec3(0.,1.,0.),moon));
    vec2 disk = vec2(dot(d,right),dot(d,cross(moon,right)))/.031;
    float maria = fbm(disk*3.5)+.18*noise(disk*32.);
    float surfaceLight = .68+.41*smoothstep(.33,.72,maria)-.15*dot(disk,disk);
    col += vec3(.54,.71,1.)*moonrise*(.21*pow(alignment,74.)+.16*pow(alignment,650.));
    col = mix(col,vec3(.92,.97,1.)*surfaceLight,moonrise*smoothstep(.99947,.99956,alignment));
    float cloud = fbm(p*2.6+vec2(clock*.016,0.)) + .17*fbm(p*11.);
    col = mix(col,mix(vec3(.09,.12,.19),vec3(1.,.97,.92),day),
              smoothstep(.57-clouds*.21,.82-clouds*.18,cloud)*smoothstep(0.,.19,h)*.83);
    return mix(col,horizon,clouds*.56);
}
vec3 rock(vec2 p) {
    return textureGrad(texture0,vec2(.505,.255)+fract(p)*.24,dFdx(p)*.24,dFdy(p)*.24).rgb;
}
vec3 cliff(vec3 p, vec3 n) {
    vec3 weight = n*n;
    weight *= weight;
    weight /= dot(weight,vec3(1.));
    vec3 layers = p*vec3(.17,.26,.17);
    layers.y += .18*sin(p.x*.18+p.z*.13);
    return rock(layers.zy)*weight.x + rock(layers.xz)*weight.y + rock(layers.xy)*weight.z;
}
float beamIntensity() {
    vec3 ray = world-lens;
    float forward = dot(ray,torch);
    if (forward <= 0. || forward >= 27.) return 0.;
    float d2 = dot(ray,ray);
    float cone = smoothstep(.925,.987,forward*inversesqrt(d2));
    return cone*(1.-smoothstep(19.,27.,forward))*2.85/(1.+.044*d2);
}

// Eyelids mask the iris on the curved face rather than stretching it during a blink.
vec3 eyes(vec3 skinColor) {
    vec2 face = (uv-.5)*vec2(256.,-280.);
    vec2 p = vec2(abs(face.x)-33.,face.y+8.);
    float aa = clamp(fwidth(p.y)*.53,.32,2.);
    if (abs(p.x)>18. || abs(p.y)>12.) return skinColor;
    float cycle = mod(clock+.27*sin(clock*1.36)+.33*sin(clock*.6),3.83);
    float blink = smoothstep(2.,2.075,cycle)*(1.-smoothstep(2.1,2.25,cycle));
    float x = p.x/15.4, y = p.y-1.25*x;
    float curve = max(0.,1.-x*x);
    float low = (-4.25+blink*2.)*curve;
    float high = mix(5.45*curve*(1.-x*.16),low,blink);
    float rim = 1.-smoothstep(.92,1.06,abs(x));
    float opening = smoothstep(-aa,aa,min(y-low,high-y))*rim*(1.-blink);
    float glance = 1.1*tanh(3.*sin(clock*1.71)+1.3*sin(clock*3.71));
    vec2 iris = p+vec2(.65-sign(face.x)*glance,-.44*sin(clock*2.15));
    float radius = length(iris);
    vec3 brown = vec3(.34,.21,.115)*(.95+.17*sin(atan(iris.y,iris.x)*43.+radius));
    brown *= 1.-.72*smoothstep(4.7,5.8,radius);
    vec3 pupil = mix(vec3(.032,.024,.018),brown,smoothstep(2.2,2.9,radius));
    vec3 white = vec3(.81,.766,.71)*(1.-.48*x*x);
    vec3 eyeColor = mix(pupil,white,smoothstep(5.7-aa,5.7+aa,radius));
    eyeColor *= .49+.51*smoothstep(0.,4.,high-y);
    eyeColor += 1.-smoothstep(.42,1.+aa*.4,length(iris-vec2(-sign(face.x)*1.9,2.1)));
    float lash = 1.-smoothstep(.48,.89+aa,abs(y-high));
    return mix(skinColor,eyeColor,opening)*(1.-rim*.76*lash);
}
void main() {
    if (surface == 6) {
        finalColor = flame(world-fire);
        return;
    }
    if (shadowPass != 0) {
        if (surface == 0 && texture(texture0,uv).a < .36) discard;
        float depth = lightDepth(world)*255.;
        finalColor = vec4(floor(depth)/255.,fract(depth),0.,1.);
        return;
    }
    vec3 delta = world-eye;
    float dist = length(delta);
    vec3 d = delta/max(.0001,dist);
    float day = smoothstep(-.17,.18,sun.y);
    float dusk = 1.-smoothstep(.0,.34,abs(sun.y));
    vec3 horizon = mix(vec3(.075,.105,.18),vec3(.77,.86,.91),day);
    horizon = mix(horizon,vec3(.96,.56,.34),dusk*.62);
    horizon = mix(horizon,vec3(.42,.49,.55)*(.3+.7*day),clouds*.72);
    if (surface == 2) {
        finalColor = vec4(sky(d,horizon,day,dusk)+flash,1.);
        return;
    }
    if (reflection != 0 && world.y < -.03) discard;
    vec3 n = normalize(normal);
    vec3 color;
    float alpha = 1.;
    if (surface == 3) {
        vec2 p = world.xz;
        vec2 waves = vec2(fbm(p*1.9+clock*.47),fbm(p.yx*.84-clock*.31))-.5;
        float wake = 0., clearWater = 0.;
        vec2 offset = p-walker.xz;
        if (swimmer.w >= 0. && dot(offset,offset) < 12.) {
            vec2 side = vec2(swimmer.y,-swimmer.x);
            vec2 q = vec2(abs(dot(offset,side)),dot(offset,swimmer.xy));
            float pull = fract(swimmer.z+.89), kick = fract(swimmer.z+.47);
            float hands = length(q-vec2(.47,.83-pull*2.6))-.09-pull*.94;
            float feet = length(q-vec2(.33,-.57-kick*2.7))-.11-kick*.87;
            float edge = min(abs(hands),abs(feet)) + waves.x*.08;
            wake = (exp(-abs(hands)*9.)*(1.-smoothstep(.12,.68,pull))*smoothstep(0.,.13,pull)
                  + exp(-abs(feet)*8.)*(1.-smoothstep(.11,.55,kick))*smoothstep(0.,.11,kick))*(.33+.67*swimmer.w);
            clearWater = 1.-smoothstep(.68,1.55,length(q*vec2(1.25,.8)));
            waves += normalize(offset+vec2(.0001))*sin(edge*49.)*wake*.42;
        }
        if (dog.w > 0.) {
            vec2 fromDog = p-dog.xy;
            float radius = length(fromDog);
            if (radius < 1.45) {
                float ripple = sin(radius*23.-dog.z*12.56637+waves.x*2.);
                float strength = dog.w*smoothstep(.12,.36,radius)*(1.-smoothstep(.36,1.35,radius));
                waves += fromDog*strength*ripple*.64;
                wake += strength*smoothstep(.52,1.,ripple)*.56;
                clearWater = max(clearWater,dog.w*(1.-smoothstep(.46,.96,radius)));
            }
        }
        vec2 st = gl_FragCoord.xy/resolution;
        vec3 mirror = texture(texture1,clamp(vec2(st.x,1.-st.y)+waves*.046,.002,.998)).rgb;
        n = normalize(vec3(waves.x*.21,1.,waves.y*.21));
        float fresnel = pow(1.-abs(dot(n,d)),3.);
        float glint = pow(max(0.,dot(reflect(d,n),sun)),240.);
        color = mix(vec3(.035,.32,.36)*(.23+.77*day),mirror,.27+.68*fresnel)+glint*day;
        float ice = smoothstep(.43,.62,snow);
        color = mix(color,vec3(.67,.84,.91)*(.19+.81*day)*(.8+.34*fbm(p)),ice);
        float shimmer = pow(max(0.,dot(reflect(d,n),moon)),180.);
        color += vec3(.55,.72,1.)*(.055+.76*shimmer)*(1.-day)*(1.-.78*clouds);
        color += vec3(.8,.81,.66)*beamIntensity()*(.12+.32*ice);
        color += vec3(.67,.88,.96)*wake*(.18+.82*day)*smoothstep(-.22,.26,waves.x+waves.y);
        alpha = mix(.73+.26*fresnel-.35*clearWater,1.,ice);
    } else {
        float cover = snow;
        int tag = surface == 4 ? int(tint.a*255.+.5) : 0;
        if (surface == 1) {
            vec2 p = world.xz;
            float field = fbm(p*.13), grain = noise(p*16.);
            float detail = 1.-smoothstep(.025,.16,max(length(dFdx(world)),length(dFdy(world))));
            vec3 grass = mix(vec3(.22,.32,.115),vec3(.68,.69,.31),field);
            if (season == 0) grass *= vec3(.84,1.1,.99);
            if (season == 2) grass *= vec3(1.3,.91,.77);
            float strata = fbm(vec2(dot(p,vec2(.13,.09)),world.y*.46+field));
            vec3 stone = cliff(world,n)*mix(vec3(.50,.55,.64),vec3(1.18,1.13,1.04),strata);
            color = mix(vec3(.63,.55,.38),grass,smoothstep(.12,1.9,world.y+field*.46));
            float alpine = smoothstep(26.,53.,world.y+field*9.);
            color = mix(color,stone,max(alpine,1.-smoothstep(.54,.87,n.y+field*.22-.1)));
            color *= .95+.16*(grain-.5)*detail+.12*noise(p*2.9);
            float drift = world.y+field*13.+strata*8.+n.z*5.;
            cover = max(cover,smoothstep(54.,72.,drift)*smoothstep(.33,.74,n.y+field*.21));
            vec2 shadow = world.xz-walker.xz+keyLight.xz*.43;
            color *= 1.-.39*exp(-dot(shadow,shadow)*2.)*smoothstep(-.2,.0,walker.y);
        } else if (surface == 4) {
            color = tint.rgb;
            if (tag == 1 || tag == 2) {
                color = mix(color,vec3(.44,.27,.20),skin);
                color *= .968+.062*noise((local.xy+local.z*.51)*480.);
                if (tag == 1) {
                    color = eyes(color*texture(texture0,uv).rgb);
                    color *= .84+.16*smoothstep(-.6,.24,n.y);
                } else {
                    float neck = (1.-smoothstep(.055,.08,abs(local.x)))*smoothstep(1.45,1.53,local.y);
                    color *= 1.-neck*.32;
                }
            }
            if (tag == 3) color = coat;
            if (tag == 5) {
                finalColor = vec4(1.,.98,.84,1.);
                return;
            }
            if (tag == 6) {
                float strand = local.x+.28*local.z+.012*sin(local.y*23.);
                color *= .56+.64*noise(vec2(strand*1100.,local.z*42.))+.29*noise(local.xy*170.);
            } else if (tag == 8) {
                // Use bind-space coordinates so markings follow the moving coat.
                vec2 st = vec2(local.z+.51*local.x,local.y-.28*local.z+.56*local.x);
                float grain = noise(st*vec2(81.,490.)+noise(st*36.)*2.3);
                float nap = fbm(st*vec2(13.,27.));
                float detail = 1.-smoothstep(5.,27.,dist);
                color *= .81+.32*nap+detail*.31*(grain-.5);
                color += vec3(.16,.13,.10)*pow(max(0.,1.-abs(dot(n,d))),3.)*(.42+.58*grain);
            } else if (tag == 9) {
                color += vec3(.56,.68,.79)*pow(max(0.,dot(reflect(d,n),keyLight)),52.);
            } else if (tag == 10) {
                vec2 vane = vec2(local.z+abs(local.x)*.44,local.y-local.z*.16);
                color *= .83+.29*noise(vane*vec2(220.,53.))+.08*sin(132.*vane.y);
            } else if (tag == 11) {
                vec2 scales = local.zy*vec2(78.,98.);
                scales.x += .5*mod(floor(scales.y),2.);
                color *= .81+.32*noise(floor(scales))+.21*smoothstep(.35,.5,length(fract(scales)-.5));
                color += vec3(.19,.31,.33)*pow(max(0.,1.-abs(dot(n,d))),2.);
            } else if (tag == 0 || tag >= 3) {
                vec2 cloth = local.xy+local.z*vec2(.67,.28);
                float crease = fbm(cloth*vec2(13.,64.)+noise(cloth*9.)*2.);
                color *= .67+.43*crease+.20*noise(cloth*440.);
            }
            cover = 0.;
        } else {
            vec4 sampleColor = texture(texture0,uv,-.35);
            if (sampleColor.a < mix(.36,.23,smoothstep(48.,190.,dist))) discard;
            color = sampleColor.rgb*tint.rgb;
            if (surface == 7 && uv.x < .25) {
                vec2 wood = uv * vec2(3200., 74.);
                wood.x += 1.8 * noise(wood * vec2(.12, .32));
                float grain = noise(wood) + .55 * noise(wood * vec2(3.7, 1.8)) - .775;
                float detail = 1. - smoothstep(.28, 1.4, fwidth(wood.x));
                color = color * vec3(1.14, 1.13, 1.1) + vec3(.12, .115, .105) * grain * detail;
                color *= mix(.62, 1., smoothstep(0., .55, world.y));
            }
            if (season == 2 && (surface == 5 || (uv.y < .25 && uv.x < .25))) color *= vec3(2.4,.82,.38);
            if (!gl_FrontFacing && uv.y < .25) n.y = abs(n.y);
        }
        color = mix(color,vec3(.88,.92,.96),cover*smoothstep(.12,.74,n.y));
        float shade = visibility(n);
        float diffuse = max(0.,dot(n,keyLight))*shade;
        if (tag == 1 || tag == 2)
            diffuse = max(0.,(dot(n,keyLight)+.26)/1.26)*shade;
        vec3 light = vec3(.14,.18,.30) + day*(vec3(.34,.35,.33)+n.y*.09);
        light *= .86+.14*shade;
        float moonlight = smoothstep(.0,.25,moon.y)*(1.-.78*clouds);
        light += vec3(.55,.73,1.)*moonlight*(.14+.46*diffuse);
        light += vec3(1.,.96,.84-dusk*.26)*diffuse*smoothstep(0.,.16,sun.y)*(1.-.72*clouds)*.68;
        if (surface == 4) light += portrait*vec3(1.,.94,.86)*(.28+.35*max(0.,dot(-d,n)));
        light += vec3(1.,.94,.79)*beamIntensity();
        vec3 toFire = world-fire;
        float incidence = max(0.,dot(n,-toFire)*inversesqrt(.01+dot(toFire,toFire)));
        light += vec3(1.,.44,.12)*fireHeat*mix(2.65,.68,day)*flicker()*
                 (.36+.64*incidence)/(1.+dot(toFire,toFire));
        color *= light;
        if (surface == 0 && fireHeat > 0. && length(toFire.xz) < .48 && abs(toFire.y+.25) < .25) {
            float coal = fbm(world.xz*32.+world.y*17.);
            float inner = 1.-smoothstep(.12,.46,length(toFire.xz));
            color += vec3(1.,.19,.015)*inner*fireHeat*smoothstep(.38,.71,coal)*flicker();
        }
    }
    // Thin air above the valley keeps sunlit ridges distinct at long range.
    float altitude = smoothstep(8.,85.,max(eye.y,0.)*.35+world.y*.65);
    float density = mix(.0023,.00086,altitude)+clouds*clouds*.008;
    float fog = 1.-exp(-max(0.,dist-24.)*density);
    fog = max(fog,mist*exp(-max(world.y,0.)*.085)*smoothstep(9.,170.,dist));
    vec3 air = mix(horizon,vec3(.41,.61,.84),day*(1.-clouds)*altitude*.52);
    color = mix(color,air,fog);
    if (dist > 560.)
        color = mix(color,sky(d,horizon,day,dusk),smoothstep(560.,700.,dist));
    finalColor = vec4(color+flash,alpha);
}
