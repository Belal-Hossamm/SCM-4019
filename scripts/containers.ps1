param([Parameter(Mandatory)]$Tag)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
docker build -f Credits/Dockerfile -t "scm-4019-credits:$Tag" .
docker build -f Rentals/Dockerfile -t "scm-4019-rentals:$Tag" .
$net="scm-4019-$([guid]::NewGuid().ToString('N'))"
docker network create $net
try {
    $b=docker run -d --network $net --network-alias credits "scm-4019-credits:$Tag"
    try {
        $a=docker run -d --network $net -p 127.0.0.1:5019:5019 -e JWT_KEY -e CREDITS_URL=http://credits:5419 "scm-4019-rentals:$Tag"
        try {
            docker ps --filter "network=$net"
            dotnet Lab/bin/Debug/net10.0/Lab.dll docker
        } finally { docker rm -f $a }
    } finally { docker rm -f $b }
} finally { docker network rm $net }
