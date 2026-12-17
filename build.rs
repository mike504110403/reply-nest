use std::{env, path::PathBuf, process::Command};
fn main() {
    for name in ["icons.rc", "ReplyNest.ico", "Paused.ico"] {
        println!("cargo:rerun-if-changed={name}");
    }
    println!("cargo:rerun-if-env-changed=WINDRES");
    let out = PathBuf::from(env::var_os("OUT_DIR").unwrap());
    let msvc = env::var("CARGO_CFG_TARGET_ENV").unwrap() == "msvc";
    let file = out.join(if msvc { "icons.res" } else { "icons.o" });
    let status = if msvc {
        Command::new("rc")
            .arg("/fo")
            .arg(&file)
            .arg("icons.rc")
            .status()
    } else {
        Command::new(env::var_os("WINDRES").unwrap_or_else(|| "windres".into()))
            .args(["-i", "icons.rc", "-O", "coff", "-o"])
            .arg(&file)
            .status()
    };
    assert!(status
        .expect("Install Windows SDK rc.exe or GNU windres")
        .success());
    println!("cargo:rustc-link-arg={}", file.display());
}
