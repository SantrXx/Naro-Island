// Naro 1.2 · GPL-3.0-only. stdin: signed little-endian 16 kHz mono.
// stdout: incremental UTF-8 previews and finalized time-stamped words.
use std::{env,fs,io::{self,Read,Write}};
use tinyasr::{Event,Files,Models,Session,Word};

fn emit(events: Vec<Event>) {
    for event in events {
        match event {
            Event::Commit(words) => {
                for Word{text,start,end,join} in words {
                    println!("W\t{}\t{}\t{}\t{}",(start*1000.).round() as u64,
                        (end*1000.).round() as u64,join as u8,text.replace(['\r','\n','\t']," "));
                }
            }
            Event::Partial{open,tail} => {
                let mut text=String::new();
                for word in open.iter().chain(&tail) {
                    if !word.join && !text.is_empty(){text.push(' ');}
                    text.push_str(&word.text);
                }
                println!("P\t{}",text.replace(['\r','\n','\t']," "));
            }
            _ => {}
        }
    }
    let _=io::stdout().flush();
}

fn main() -> Result<(),Box<dyn std::error::Error>> {
    let lang=env::args().nth(1).ok_or("language")?;
    let asr=fs::read("en-ru-uk.tzf")?;
    let vad=fs::read("silero_vad.onnx")?;
    let mut models=Models::load(Files{asr:&asr,vad:&vad})?;
    models.set_threads(std::thread::available_parallelism().map_or(1,|n|n.get().min(4)));
    let mut session=Session::new(&models,&lang,Default::default())?;
    let mut input=io::stdin().lock();
    let mut data=[0u8;3200];
    loop {
        let mut n=0;
        while n<data.len(){
            let count=input.read(&mut data[n..])?;
            if count==0 {break}
            n+=count;
        }
        if n==0 {break}
        if n%2!=0{return Err("truncated PCM".into())}
        let samples:Vec<_>=data[..n].chunks_exact(2)
            .map(|pair|i16::from_le_bytes([pair[0],pair[1]]) as f32/32768.).collect();
        emit(session.push(&samples));
    }
    emit(session.finish());
    Ok(())
}
