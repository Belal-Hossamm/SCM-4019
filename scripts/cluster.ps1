param([Parameter(Mandatory)]$Tag)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$env:KUBECONFIG="$PWD/.local/config"
$ns='scm-4019'
if (!(Test-Path $env:KUBECONFIG)) {
    kind create cluster --name $ns --kubeconfig $env:KUBECONFIG --image kindest/node:v1.37.0@sha256:a1ed56cfb0e7b93589bdf97c8cd566405a265939e3620fc4f5de89adff580ae5 --wait 120s
}
if ((kubectl config current-context) -ne "kind-$ns") { throw 'Wrong cluster' }
kubectl get nodes
kind load docker-image "scm-4019-credits:$Tag" "scm-4019-rentals:$Tag" --name $ns
kubectl apply -f deploy/namespace.yaml
kubectl -n $ns create configmap rules --from-file=assignment-config.json --dry-run=client -o yaml | kubectl apply -f -
@{apiVersion="v1";kind="Secret";metadata=@{name="signing";namespace=$ns};stringData=@{JWT_KEY=$env:JWT_KEY}} | ConvertTo-Json | kubectl apply --server-side -f -
kubectl -n $ns delete deployment credits rentals --ignore-not-found --wait=true
(Get-Content deploy/services.yaml -Raw).Replace('GIT_SHA',$Tag) | kubectl apply -f -
function Wait-Equipment {
    foreach ($service in 'credits','rentals') {
        kubectl -n $ns rollout status deployment/$service --timeout=150s
    }
    kubectl -n $ns get pods -o wide
}
Wait-Equipment
Write-Output 'Replacing the empty service pair before acceptance'
kubectl -n $ns rollout restart deployment/credits deployment/rentals
Wait-Equipment
$forward=Start-Process kubectl -ArgumentList '-n scm-4019 port-forward --address 127.0.0.1 service/rentals 5019:5019' -WindowStyle Hidden -PassThru
try {
    Start-Sleep 2
    if ($forward.HasExited) { throw 'Port forward failed' }
    dotnet Lab/bin/Debug/net10.0/Lab.dll kubernetes
} finally { if (!$forward.HasExited) { $forward.Kill() } }
