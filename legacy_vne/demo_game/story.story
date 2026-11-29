@title 房间里的第一句话
@size 1920x1080
@style main.style
@cast 凛 rin scale=0.95

#start
@bg room fade=0.8
@bgm room loop vol=0.45 fade=1.2
@wait 0.6
：午后的光从窗帘缝里漏进来。
@show 凛 pos=center fade=0.6
凛：你终于醒了。
凛：我做了一个很长的梦，梦里你不在。
@choice
- 「我在呢。」 -> warm
- 「你是谁？」 -> cold
@end

#warm
@se click
凛：……那就好。
凛：说好了，今天哪儿也别去。
@ending

#cold
@se click
凛：你连我都忘了？
凛：算了，从今天重新认识也可以。
@ending
