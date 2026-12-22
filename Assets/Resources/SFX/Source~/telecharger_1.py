import csv,re,urllib.parse,sys,os
out=[]
k=re.compile(r"karoryfer/percussion/(sword|jew|big_metal|chain|shoe|pitch)|wood-metal-SFX/(metal|hammer)|cc0-sfx-2/sfx100v2_(metal|stones)|breaking-falling-hit-sfx/bfh1_(metal|rock)|RPG-SFX/(blade|chain|metal|stones)|Retail Therapy.*Metal|Misc/wav/Hydraulic|Big Knife|Small Knife - (Uns|Scrape [12])|Smol Mechanisms.*(Wrench|Ratchet|Spring)|Metal Hinge|impactMetal|drawKnife|knifeSlice|metal(Latch|Click|Pot)|metal_interactions|100-CC0-SFX/(metal|machine)|loop_machine|sfx-loops/machine|VCSO-2-CE/Percussion/(Anv|Ratch)|lid-swirl|thunder\.wav|Bass Drum 1/.*v7|redeclipse.*|impact(Mining|Plate_heavy|Bell_heavy|Generic)|explosion|lowFrequency|Tub|creature|monster|roar|growl",re.I)
for r in csv.DictReader(open('CATALOG.csv')):
    p=r['path']
    if r['source'] not in('lavender-cc0-sounds','stargate-sample-pack','redeclipse-ambience') or not k.search(p): continue
    if re.search('m4a|music|vsay|BB_2HTC|warfork',p) or float(r['duration_s'])>90: continue
    if 'MMRetro' in p and ('/ogg/' in p or 'Hydraulic' not in p): continue
    n=re.sub(r'[^A-Za-z0-9.]+','_','__'.join(p.split('/')[-3:]))
    out.append(('https://raw.githubusercontent.com/Robj1925/free-sfx-library/main/'+urllib.parse.quote(p),n))
for l in open('vcsl.txt'):
    p=l.strip()
    if re.search(r'Struck Idiophones/(Anvil|Brake Drum|Gong 1|Gong 2|Ratchet|Clash Cymbals 1|Clash Cymbals 2|Tubular Bells 1)/|metalscrape',p) and p[-3:] in('wav','mp3'):
        out.append(('https://raw.githubusercontent.com/sgossner/VCSL/master/'+urllib.parse.quote(p),'VCSL_'+re.sub(r'[^A-Za-z0-9.]+','_',p.split('/')[-1])))
for u,n in out: print(f'url = "{u}"\noutput = "src/{n}"')
print(len(out),file=sys.stderr)
