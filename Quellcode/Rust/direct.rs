// SaarOSS Game Capture. Windows x64, one synchronous HEVC session per capture.
// The host owns the D3D11 device and texture until close, and serializes calls.
use std::ffi::c_void;
type Ptr=*mut c_void;
#[link(name="kernel32")]
extern "system" {
    fn LoadLibraryExW(name:*const u16,file:Ptr,flags:u32)->Ptr;
    fn GetProcAddress(lib:Ptr,name:*const u8)->Ptr;
    fn FreeLibrary(lib:Ptr)->i32;
}
extern "C" {
    fn abi_size()->u32;
    fn abi_open(a:Ptr,create:Ptr,dev:Ptr)->i32;
    fn abi_init(a:Ptr,w:u32,h:u32,fps:u32,rate:u32,av1:u32)->i32;
    fn abi_register(a:Ptr,tex:Ptr)->i32;
    fn abi_buffer(a:Ptr)->i32;
    fn abi_map(a:Ptr)->i32;
    fn abi_encode(a:Ptr,index:u32,key:u32)->i32;
    fn abi_lock(a:Ptr,ptr:*mut Ptr,len:*mut u32)->i32;
    fn abi_unlock(a:Ptr)->i32;
    fn abi_unmap(a:Ptr)->i32;
    fn abi_destroy(a:Ptr,phase:u32);
}
pub struct Encoder {
    lib:Ptr, storage:Vec<u64>, phase:u32, fps:u32, frame:u32
}
// Copy from the locked driver buffer once, straight into a reusable AVI chunk.
// Keep the pipe and audio processing outside the NVENC lock.
unsafe fn packet(out:*mut u8, capacity:u32, raw:Ptr, size:u32)->bool{
    if raw.is_null() || out.is_null() || size==0 || size>capacity.saturating_sub(9){return false;}
    let n=size as usize;
    std::ptr::copy_nonoverlapping(b"00dc".as_ptr(),out,4);
    std::ptr::copy_nonoverlapping(size.to_le_bytes().as_ptr(),out.add(4),4);
    std::ptr::copy_nonoverlapping(raw.cast::<u8>(),out.add(8),n);
    if n&1!=0 { *out.add(8+n)=0; }
    true
}
impl Encoder {
    fn api(&mut self)->Ptr { self.storage.as_mut_ptr().cast() }
    unsafe fn submit(&mut self, out:*mut u8, capacity:u32)->Result<u32,i32>{
        let a=self.api();
        status(5,abi_map(a))?;
        let key=self.frame%self.fps==0;
        let result=(||{
            status(6,abi_encode(a,self.frame,key as u32))?;
            let mut raw=std::ptr::null_mut();
            let mut size=0;
            status(7,abi_lock(a,&mut raw,&mut size))?;
            let valid=packet(out,capacity,raw,size);
            status(8,abi_unlock(a))?;
            if !valid { return Err(-801); }
            Ok(size)
        })();
        // Always release the mapped texture even on driver errors.
        status(9,abi_unmap(a))?;
        if result.is_ok(){ self.frame=self.frame.wrapping_add(1); }
        result
    }
}
impl Drop for Encoder {
    fn drop(&mut self){
        unsafe{abi_destroy(self.api(),self.phase); FreeLibrary(self.lib);}
    }
}
fn status(stage:i32,code:i32)->Result<(),i32>{
    if code==0 {Ok(())}else{Err(-stage*100-code)}
}
#[no_mangle]
pub unsafe extern "C" fn direct_open(dev:Ptr,tex:Ptr,w:u32,h:u32,fps:u32,mbps:u32,av1:u32,out:*mut *mut Encoder)->i32{
    if av1>1 || out.is_null() || dev.is_null() || tex.is_null() || !(1..=240).contains(&fps)
        || !(1..=500).contains(&mbps) || !(320..=8192).contains(&w)
        || !(160..=8192).contains(&h) || w%4!=0 || h%2!=0{return -1;}
    *out=std::ptr::null_mut();
    let name:Vec<u16>="nvEncodeAPI64.dll\0".encode_utf16().collect();
    let lib=LoadLibraryExW(name.as_ptr(),std::ptr::null_mut(),0x800); // SYSTEM32 only
    if lib.is_null(){return -2;}
    let mut enc=Box::new(Encoder{lib,storage:vec![0;(abi_size() as usize+7)/8],phase:0,fps,frame:0});
    let create=GetProcAddress(lib,b"NvEncodeAPICreateInstance\0".as_ptr());
    if create.is_null(){return -3;}
    let a=enc.api();
    let result:Result<(),i32>=(||{
        status(1,abi_open(a,create,dev))?; enc.phase=1;
        status(2,abi_init(a,w,h,fps,mbps*1_000_000,av1))?; enc.phase=2;
        status(3,abi_register(a,tex))?; enc.phase=3;
        status(4,abi_buffer(a))?; enc.phase=4;
        Ok(())
    })();
    if let Err(code)=result {return code;}
    *out=Box::into_raw(enc);
    0
}
#[no_mangle]
pub unsafe extern "C" fn direct_packet(enc:*mut Encoder,out:*mut u8,capacity:u32)->i32{
    if enc.is_null() || out.is_null() || capacity==0 {return -1;}
    (*enc).submit(out,capacity).map(|size|size as i32).unwrap_or_else(|e|e)
}
#[no_mangle]
pub unsafe extern "C" fn direct_close(enc:*mut Encoder){
    if !enc.is_null(){drop(Box::from_raw(enc));}
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn avi_chunk(){
        let mut input=[1u8,2,3,4]; let mut dest=[0xffu8;16];
        unsafe{
            let src=input.as_mut_ptr().cast();
            assert!(!packet(dest.as_mut_ptr(),11,src,3));
            assert!(packet(dest.as_mut_ptr(),12,src,3));
            assert_eq!(&dest[..13],&[48,48,100,99,3,0,0,0,1,2,3,0,255]);
            assert!(packet(dest.as_mut_ptr(),16,src,4));
            assert_eq!(&dest[8..13],&[1,2,3,4,255]);
        }
    }
    #[test] fn guards(){
        unsafe{
            assert_eq!(direct_packet(std::ptr::null_mut(),std::ptr::null_mut(),0),-1);
            direct_close(std::ptr::null_mut());
            assert!(abi_size()>8192);
        }
    }
}
