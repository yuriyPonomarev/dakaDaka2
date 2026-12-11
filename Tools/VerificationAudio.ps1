# Windows Unity 6000.2.5f1 recognizes -disableaudio in Editor and Player startup.
# FMOD still mixes but discards the device output. The project flag carries explicit opt-in to proof clients.
function Get-VerificationAudioArguments([switch]$EnableAudio) {
    if ($EnableAudio) { return '-ember-proof-enable-audio' }
    return '-disableaudio'
}
