param([int]$Seed = 12345, [ValidatePattern('^[a-z0-9-]+$')][string]$Tag = 'inspection')

throw "DEFERRED: Layout family review for seed $Seed ($Tag) needs interactive GameView and Recorder audio. No background capture with those inputs has been verified."
