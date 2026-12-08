(() => {
    // Setari -> Dezvoltare -> Chei de amprentare: the trust statement (.bst, a few hundred bytes) goes to the server with one HTTP request made by the browser, so the server sees the
    // real connection (it accepts the file only from the server itself, 127.0.0.1) and the page only shows the answer. Also saves a text the page made as a file for download.
    window.trustUpload = {
        async send(inputId) {
            const file = document.getElementById(inputId)?.files?.[0];
            if (!file) return { ok: false, message: "Nu s-a găsit fișierul ales. Alege-l din nou." };
            if (file.size > 8192) return { ok: false, message: "Fișierul este prea mare pentru o declarație de încredere." };
            try {
                const response = await fetch("/api/chei/declaratie", { method: "POST", headers: { "X-Requested-With": "BlazorStoc", "Content-Type": "application/octet-stream" }, body: file });
                let body = null;
                try { body = await response.json(); } catch { }
                if (response.status === 200 && body) return { ok: !!body.ok, message: body.message ?? "" };
                return { ok: false, message: body?.error ?? (response.status === 403 ? "Nu ai dreptul să adaugi chei de încredere." : response.status === 401 ? "Sesiunea a expirat: autentifică-te din nou." : "Încărcarea a eșuat (cod " + response.status + ").") };
            } catch { return { ok: false, message: "Conexiunea s-a întrerupt. Reîncearcă." }; }
        },
        async readText(inputId) {
            const file = document.getElementById(inputId)?.files?.[0];
            if (!file) return null;
            if (file.size > 8192) return null;
            return await file.text();
        },
        download(fileName, text) {
            const link = document.createElement("a");
            link.href = URL.createObjectURL(new Blob([text], { type: "application/json" }));
            link.download = fileName;
            document.body.appendChild(link); link.click(); link.remove();
            setTimeout(() => URL.revokeObjectURL(link.href), 2000);
        }
    };
})();
