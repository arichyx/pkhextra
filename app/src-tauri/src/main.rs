// Prevents additional console window on Windows in release, DO NOT REMOVE!!
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]
// The executable is called PKHeXtra (the name shown in the Dock), not snake_case
#![allow(non_snake_case)]

fn main() {
    app_lib::run()
}
