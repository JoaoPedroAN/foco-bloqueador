function Invoke-FocoDev([hashtable]$Pedido) {
    if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Exclusivo do runner' }
    $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', 'foco-servico-dev', 'InOut', 'Asynchronous', 'Identification')
    try {
        $pipe.Connect(10000)
        $utf = [Text.UTF8Encoding]::new($false)
        $bytes = $utf.GetBytes(($Pedido | ConvertTo-Json -Depth 12 -Compress) + [char]10)
        $pipe.Write($bytes,0,$bytes.Length)
        $t = [IO.StreamReader]::new($pipe,$utf).ReadLineAsync()
        if (!$t.Wait(20000)) { throw 'Tempo de resposta esgotado' }
        $r = $t.Result | ConvertFrom-Json
        if ($r.ok -isnot [bool] -or !$r.ok) { throw 'Comando recusado' }
        $r
    } finally { $pipe.Dispose() }
}
