import csv,re,urllib.parse
k=re.compile(r"Organic Wooshes/(?!Twirl But)|Box of Screws|Silverware|Pull Saw|Fake Thunder|Woom|glass_break|glass_0|air_0|Hiss1.wav|Heavy Thonks|Beefy|Bang on Shelf|Unpleasant Scr|footstep_(0|wet)|footstep_concrete|Course Fabric|Coat Hangers|Toaster|cloth|eerie_wind|Good Thunk")
for r in csv.DictReader(open('CATALOG.csv')):
    p=r['path']
    if r['source'] in('lavender-cc0-sounds','redeclipse-ambience') and k.search(p) and not re.search('warfork|/ogg/|m4a|BB_2HTC',p):
        n=re.sub(r'[^A-Za-z0-9.]+','_','__'.join(p.split('/')[-2:]))
        print(f'url = "https://raw.githubusercontent.com/Robj1925/free-sfx-library/main/{urllib.parse.quote(p)}"\noutput = "src/{n}"')
