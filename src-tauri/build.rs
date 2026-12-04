fn main() {
    println!("cargo:rerun-if-changed=../ui");
    println!("cargo:rerun-if-env-changed=OPENRAID_BUILD_UTC");
    let build_utc = std::env::var("OPENRAID_BUILD_UTC").unwrap_or_else(|_| "dev-build".to_string());
    println!("cargo:rustc-env=OPENRAID_BUILD_UTC={build_utc}");
    tauri_build::build();
}
