package main

import (
	"crypto/sha256"
	_ "embed"
	"fmt"
	"os"
	"path/filepath"
	"syscall"
	"unsafe"
)

//go:embed index.html
var page []byte

func w(s string) *uint16 {
	p, err := syscall.UTF16PtrFromString(s)
	if err != nil {
		panic(err)
	}
	return p
}

func launch() error {
	cache, err := os.UserCacheDir()
	if err != nil {
		return err
	}
	dir := filepath.Join(cache, "DevAlexzin", "Movilador")
	if err = os.MkdirAll(dir, 0700); err != nil {
		return err
	}
	path := filepath.Join(dir, fmt.Sprintf("LyXel-%x.html", sha256.Sum256(page)))
	if err = os.WriteFile(path, page, 0600); err != nil {
		return err
	}
	open := syscall.NewLazyDLL("shell32.dll").NewProc("ShellExecuteW")
	result, _, _ := open.Call(0, uintptr(unsafe.Pointer(w("open"))), uintptr(unsafe.Pointer(w(path))), 0, 0, 1)
	if result <= 32 {
		return fmt.Errorf("No se pudo abrir el navegador (código %d). Abre %s manualmente.", result, path)
	}
	return nil
}

func main() {
	if err := launch(); err != nil {
		syscall.NewLazyDLL("user32.dll").NewProc("MessageBoxW").Call(0, uintptr(unsafe.Pointer(w(err.Error()))), uintptr(unsafe.Pointer(w("Movilador · DevAlexzin"))), 16)
		os.Exit(1)
	}
}
