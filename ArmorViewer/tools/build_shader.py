"""Build a standalone shader bundle using Windows' D3D compiler and the game's
serialized Unity binding template. Does not change any installed game asset.
Requires UnityPy in the existing work/python-libs tool directory.
"""
from pathlib import Path
import sys, struct, ctypes as c, copy, hashlib, json
ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'work/python-libs'))
import UnityPy
from UnityPy.helpers.CompressionHelper import decompress_lz4,compress_lz4
GAME=Path(sys.argv[1]) if len(sys.argv)>1 else Path('D:/steam/steamapps/common/Easy Red 2/Easy Red 2_Data')
DEST=Path(__file__).resolve().parents[1]/'source'
def blob_bytes(ptr):
    table=c.cast(ptr,c.POINTER(c.POINTER(c.c_void_p))).contents
    data=c.WINFUNCTYPE(c.c_void_p,c.c_void_p)(table[3])(ptr)
    size=c.WINFUNCTYPE(c.c_size_t,c.c_void_p)(table[4])(ptr)
    value=c.string_at(data,size)
    c.WINFUNCTYPE(c.c_ulong,c.c_void_p)(table[2])(ptr)
    return value
def compile_shader(stage):
    src=(Path(__file__).parent/'viewer.hlsl').read_bytes()
    compiler=c.WinDLL('d3dcompiler_47').D3DCompile
    compiler.argtypes=[c.c_void_p,c.c_size_t,c.c_char_p,c.c_void_p,c.c_void_p,c.c_char_p,c.c_char_p,c.c_uint,c.c_uint,c.POINTER(c.c_void_p),c.POINTER(c.c_void_p)]
    compiler.restype=c.c_long
    code,errors=c.c_void_p(),c.c_void_p()
    hr=compiler(src,len(src),b'viewer.hlsl',None,None,b'vert' if stage=='vs' else b'frag',(stage+'_4_0').encode(),1<<15,0,c.byref(code),c.byref(errors))
    message=blob_bytes(errors).decode(errors='replace') if errors else ''
    if hr:raise RuntimeError(message)
    return blob_bytes(code)
env=UnityPy.load(str(GAME/'Resources/unity_builtin_extra'))
template=next(o.read_typetree() for o in env.objects if o.type.name=='Shader' and o.read_typetree()['m_ParsedForm']['m_Name']=='UI/Default')
d=copy.deepcopy(template)
assert d['platforms'][0]==4 and len(d['offsets'][0])==1, 'Unrecognized Unity D3D11 template'
pi=0; raw=decompress_lz4(bytes(d['compressedBlob'])[d['offsets'][pi][0]:d['offsets'][pi][0]+d['compressedLengths'][pi][0]],d['decompressedLengths'][pi][0])
count=struct.unpack_from('<i',raw)[0]
entries=[struct.unpack_from('<iii',raw,4+i*12) for i in range(count)]
assert all(s==0 for _,_,s in entries)
blocks=[raw[o:o+n] for o,n,s in entries]
vs,ps=compile_shader('vs'),compile_shader('ps')
replaced=[]
for i,block in enumerate(blocks):
    # Program entries carry a length-prefixed stage stream; parameter-only
    # entries have no DXBC signature and must remain byte-for-byte unchanged.
    j=block.find(b'DXBC')
    if j<0:continue
    size=struct.unpack_from('<I',block,j+24)[0]
    assert j>=4 and j+size<=len(block)
    # First byte is the Unity D3D platform marker, preceding DXBC. Respect
    # its byte-array length and aligned suffix rather than searching offsets.
    pos=28
    keyword_count=struct.unpack_from('<i',block,24)[0]
    for _ in range(keyword_count):
        n=struct.unpack_from('<i',block,pos)[0];pos=(pos+4+n+3)&~3
    length_at=pos;code_start=pos+4
    code_len=struct.unpack_from('<I',block,length_at)[0]
    assert code_start+code_len==j+size,(i,j,code_len)
    typ=struct.unpack_from('<i',block,4)[0]
    new=vs if typ in (15,16) else ps if typ in (17,18) else None
    assert new is not None,typ
    old_end=(j+size+3)&~3
    prefix=block[code_start:j]
    payload=block[:length_at]+struct.pack('<I',len(new)+len(prefix))+prefix+new
    payload+=b'\0'*((-len(payload))%4)
    blocks[i]=payload+block[old_end:]
    replaced.append((i,typ))
assert replaced
newraw=bytearray(4+count*12);struct.pack_into('<i',newraw,0,count)
for i,block in enumerate(blocks):
    while len(newraw)%4:newraw+=b'\0'
    struct.pack_into('<iii',newraw,4+i*12,len(newraw),len(block),0);newraw+=block
compressed=compress_lz4(bytes(newraw))
d['platforms']=[4];d['offsets']=[[0]];d['compressedLengths']=[[len(compressed)]];d['decompressedLengths']=[[len(newraw)]]
d['stageCounts']=[d['stageCounts'][0]];d['compressedBlob']=list(compressed)
d['m_Name']='ERRFOArmorViewer';d['m_ParsedForm']['m_Name']='ERRFO/ArmorViewer/Surface'
p=d['m_ParsedForm']['m_SubShaders'][0]['m_Passes'][0];state=p['m_State']
# Only the base variant is retained; old UI clipping keywords must not inject
# their parameter block into this independent compositor.
for key,parameter in [('progVertex',0),('progFragment',5)]:
    program=p[key];program['m_PlayerSubPrograms']=[[],[],[],[program['m_PlayerSubPrograms'][3][0]]]
    program['m_ParameterBlobIndices']=[[],[],[],[parameter]]
    program['m_SerializedKeywordStateMask']=[]
d['m_ParsedForm']['m_KeywordNames']=[];d['m_ParsedForm']['m_KeywordFlags']=[]
common=p['progFragment']['m_CommonParameters'];names=dict(p['m_NameIndices'])
def name_index(name):
    if name not in names:
        names[name]=max(names.values(),default=-1)+1;p['m_NameIndices'].append((name,names[name]))
    return names[name]
for name,index in [('_ViewerSelection',1),('_ViewerModelDepth',2),('_CameraDepthTexture',3)]:
    common['m_TextureParams'].append({'m_NameIndex':name_index(name),'m_Index':index,'m_SamplerIndex':index,'m_MultiSampled':False,'m_Dim':2})
common['m_ConstantBuffers'][0]['m_VectorParams'].append({'m_NameIndex':name_index('_ClipRect'),'m_Index':64,'m_ArraySize':0,'m_Type':0,'m_Dim':4})
vertex=p['progVertex']['m_CommonParameters']
matrix_buffer=name_index('ViewerMatrices')
vertex['m_ConstantBuffers'].append({'m_NameIndex':matrix_buffer,
    'm_MatrixParams':[{'m_NameIndex':name_index('_ViewerViewProjection'),'m_Index':0,'m_ArraySize':0,'m_Type':0,'m_RowCount':4},
                      {'m_NameIndex':name_index('_ViewerWorldToView'),'m_Index':64,'m_ArraySize':0,'m_Type':0,'m_RowCount':4}],
    'm_VectorParams':[],'m_StructParams':[],'m_Size':128,'m_IsPartialCB':False})
vertex['m_ConstantBufferBindings'].append({'m_NameIndex':matrix_buffer,'m_Index':4,'m_ArraySize':1})
def prop(name,value):return {'val':float(value),'name':name}
state['zTest']=prop('_ViewerZTest',4);state['zWrite']=prop('_ViewerZWrite',1)
state['culling']=prop('_ViewerCull',2)
state['rtBlend0']['srcBlend']=prop('_ViewerSrcBlend',1);state['rtBlend0']['destBlend']=prop('_ViewerDstBlend',0)
state['rtBlend0']['srcBlendAlpha']=prop('_ViewerSrcAlpha',1);state['rtBlend0']['destBlendAlpha']=prop('_ViewerDstAlpha',0)
state['m_Tags']['tags']=[('QUEUE','Transparent'),('RenderType','Opaque'),('IGNOREPROJECTOR','true')]
for propname,value in [('_ViewerZTest',4),('_ViewerZWrite',1),('_ViewerCull',2),('_ViewerSrcBlend',1),('_ViewerDstBlend',0),('_ViewerSrcAlpha',1),('_ViewerDstAlpha',0)]:
    sample=copy.deepcopy(next(x for x in d['m_ParsedForm']['m_PropInfo']['m_Props'] if x['m_Name']=='_Stencil'))
    sample['m_Name']=sample['m_Description']=propname;sample['m_DefValue[0]']=float(value)
    d['m_ParsedForm']['m_PropInfo']['m_Props'].append(sample)
for name,kind in [('_ViewerSelection',4),('_ViewerModelDepth',4),('_TextureSampleAdd',1),('_ClipRect',1)]:
    sample=copy.deepcopy(next(x for x in d['m_ParsedForm']['m_PropInfo']['m_Props'] if x['m_Name']==('_MainTex' if kind==4 else '_Color')))
    sample['m_Name']=sample['m_Description']=name;sample['m_Type']=kind;d['m_ParsedForm']['m_PropInfo']['m_Props'].append(sample)
for pass_ in d['m_ParsedForm']['m_SubShaders'][0]['m_Passes']:
    for j,h in enumerate(pass_['m_EditorDataHash']):
        digest=hashlib.md5(b'ERRFOArmorViewer012'+bytes([j])).digest()
        for k in range(16):h[f'bytes[{k}]']=digest[k]
# Small, already shipped bundle supplies the UnityFS envelope and type tree.
container=UnityPy.load(str(GAME/'StreamingAssets/CorvoBundles/er2shaders'))
bundle=next(iter(container.files.values()));sf=next(iter(bundle.files.values()))
shader=next(o for o in container.objects if o.type.name=='Shader');ab=next(o for o in container.objects if o.type.name=='AssetBundle')
shader.save_typetree(d);a=ab.read_typetree();ref={'m_FileID':0,'m_PathID':shader.path_id}
a['m_Name']=a['m_AssetBundleName']='errfo-armor-viewer-012';a['m_PreloadTable']=[ref]
a['m_Container']=[['assets/errfoarmorviewer/surface.shader',{'preloadIndex':0,'preloadSize':1,'asset':ref}]]
a['m_Dependencies']=[];ab.save_typetree(a);sf.objects={o.path_id:o for o in [shader,ab]};sf.externals=[]
unique='CAB-'+hashlib.sha256(b'ERRFOArmorViewer012'+compressed).hexdigest()[:32]
sf.name=unique;bundle.files={unique:sf};data=bundle.save(packer='lz4')
DEST.joinpath('armor-viewer.bundle').write_bytes(data)
check=UnityPy.load(data);actual=next(o.read_typetree() for o in check.objects if o.type.name=='Shader')
if actual!=d:
    def diff(a,b,path=''):
        if isinstance(a,dict) and isinstance(b,dict):
            for k in a.keys()|b.keys():
                if k not in a or k not in b:print('Missing',path,k)
                elif a[k]!=b[k]:diff(a[k],b[k],path+'/'+k)
        elif isinstance(a,list) and isinstance(b,list):
            if len(a)!=len(b):print('Length',path,len(a),len(b))
            else:
                for i,(u,v) in enumerate(zip(a,b)):
                    if u!=v:diff(u,v,path+'/'+str(i))
        else:print('Mismatch',path,a,b)
    diff(actual,d)
assert actual==d and len(list(check.objects))==2
manifest={'bundleBytes':len(data),'bundleSha256':hashlib.sha256(data).hexdigest(),'vertexSha256':hashlib.sha256(vs).hexdigest(),'pixelSha256':hashlib.sha256(ps).hexdigest(),'stages':replaced,'renderer':'Direct3D11, reversed Z','source':'Unity UI/Default binding template; independently compiled HLSL','gameAssetsChanged':False}
DEST.parent.joinpath('shader-manifest.json').write_text(json.dumps(manifest,indent=2))
print(json.dumps(manifest,indent=2))
