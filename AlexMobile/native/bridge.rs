// Alex Mobile USB bridge. GPL-3.0. Uses iPhone Link 5.1.0 by Kelvin Daniyar.
use iphone_link_apple::{mirror, physical_stream::{self,PhysicalHidCommand as Hid},usbmux};
use std::{io::{self,BufRead,Write},time::Duration,thread};

// HID dispatch waits for the device. Keep draining stdin during that wait so
// a fast mouse cannot build up a trail of stale positions in the Windows pipe.
#[derive(Default)]
struct InputQueue {
    lines: std::collections::VecDeque<String>,
    closed: bool,
}
impl InputQueue {
    fn push(&mut self, line:String) {
        if line.starts_with("move ") && self.lines.back().is_some_and(|v| v.starts_with("move ")) {
            self.lines.pop_back();
        }
        self.lines.push_back(line);
    }
}
fn input_loop() {
    use std::sync::{Arc,Condvar,Mutex};
    let shared=Arc::new((Mutex::new(InputQueue::default()),Condvar::new()));
    let writer=shared.clone();
    thread::spawn(move||{
        let (lock,ready)=&*writer;
        for line in io::stdin().lock().lines().map_while(Result::ok) {
            if line=="stop"{break}
            let mut q=lock.lock().unwrap();
            while q.lines.len()>=64 { q=ready.wait(q).unwrap(); }
            q.push(line);
            ready.notify_one();
        }
        lock.lock().unwrap().closed=true;
        ready.notify_one();
    });
    let (lock,ready)=&*shared;
    loop {
        let mut q=lock.lock().unwrap();
        while q.lines.is_empty() && !q.closed { q=ready.wait(q).unwrap(); }
        let Some(line)=q.lines.pop_front() else {break};
        ready.notify_one();
        drop(q);
        command(&line);
    }
}

#[test]
fn preserve_contact_boundaries() {
    let mut q=InputQueue::default();
    q.push("down 1 1".into());
    for i in 0..1000 {q.push(format!("move {i} 2"));}
    q.push("up 999 2".into());
    q.push("down 3 4".into());
    q.push("move 8 9".into());
    assert_eq!(q.lines,["down 1 1","move 999 2","up 999 2","down 3 4","move 8 9"]);
}

fn command(line:&str) {
    let mut fields=line.split_whitespace();
    let cmd=match fields.next() {
        Some(v @ ("down"|"move"|"up")) => {
            let mut number=|| fields.next()?.parse::<u16>().ok();
            let (Some(x),Some(y))=(number(),number()) else { return };
            Hid::Touch {contact:v!="up",x,y}
        },
        // Keep the initial center and drag together, even with a busy HID queue.
        Some("stick") => {
            let mut number=|| fields.next()?.parse::<u16>().ok();
            let (Some(x),Some(y),Some(tx),Some(ty))=(number(),number(),number(),number()) else {return};
            let mid=|a:u16,b:u16| ((a as u32+b as u32)/2) as u16;
            Hid::TouchSequence {steps:vec![
                (true,x,y,12),
                (true,mid(x,tx),mid(y,ty),10),
                (true,tx,ty,0),
            ]}
        },
        Some("keys") => {
            let Ok(usages)=fields.take(6).map(str::parse::<u8>).collect::<Result<Vec<_>,_>>() else {return};
            Hid::KeyboardUsages{usages}
        },
        Some("home")=>Hid::HomeCombo,
        Some("refresh")=>{mirror::request_live_pli();return},
        _=>return
    };
    if !physical_stream::enqueue_physical_hid_command(cmd) {eprintln!("HID");}
}
fn reason(error:&str)->&'static str {
    let text=error.to_ascii_lowercase();
    for (code,patterns) in [
        ("DEV", &["developermodedisabled","developer mode is disabled"][..]),
        ("BUSY", &["9022"]),
        ("LOCK", &["passwordprotected","deviceislocked","device locked","userdeniedpairing"]),
        ("PAIR", &["pairing record","invalidhostid","invalid host","invalidpairrecord","pairingdialogresponsepending"]),
        ("TLS", &["schannel","tls handshake","initializesecuritycontext"]),
        ("IMAGE", &["cryptex","developer disk image","imagedownload","personaliz","tss request"]),
        ("LOST", &["device not found","usb iphone not found","usb tidak ditemukan"]),
        ("TIME", &["timeout","timed out"]),
        ("SERVICE", &["invalidservice","missing port in startservice","servicelimit"]),
    ] {
        if patterns.iter().any(|word|text.contains(word)){return code}
    }
    "STREAM"
}

fn main(){
    std::panic::set_hook(Box::new(|_|eprintln!("FAIL ENGINE")));
    let Ok(devices)=usbmux::list_connected_usb_devices(Duration::from_secs(3)) else {eprintln!("FAIL USB"); return};
    let mut usb=devices.iter().filter(|d|d.connection_type=="USB");
    let Some(phone)=usb.next() else {eprintln!("FAIL USB");return};
    if usb.next().is_some(){eprintln!("FAIL MULTI");return}
    let (tx,rx)=std::sync::mpsc::sync_channel(16);
    let _=physical_stream::ALEX_STREAM.set(tx);
    let _guard=mirror::LiveClientGuard::enter();
    let (quit,stop)=std::sync::mpsc::channel();
    let closed=quit.clone();
    thread::spawn(move||{
        let mut pipe=io::stdout().lock();
        for (kind,packet) in rx {
            if pipe.write_all(&[kind]).and_then(|_|pipe.write_all(&(packet.len() as u32).to_le_bytes()))
                .and_then(|_|pipe.write_all(&packet)).and_then(|_|pipe.flush()).is_err(){break}
        }
        let _=closed.send(());
    });
    thread::spawn(move||{
        input_loop();
        let _=quit.send(());
    });
    physical_stream::set_active_session_device_identity(&phone.serial_udid,None,None,None);
    mirror::start_real_physical_usb_screen(&phone.serial_udid);
    while stop.recv_timeout(Duration::from_millis(300)).is_err(){
        match mirror::current_screen_phase().as_str(){
            "error"|"idle"=>{let detail=physical_stream::last_disconnect_reason().unwrap_or_default();eprintln!("FAIL {}",reason(&detail));break},
            _=>()
        }
    }
    mirror::global_stop_screen();
    mirror::wait_previous_physical_worker_exit(1000);
}
